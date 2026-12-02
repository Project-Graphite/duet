#include "Support.h"
#include "../shared/AacEncoder.h"

#include <audioclient.h>
#include <avrt.h>
#include <endpointvolume.h>
#include <ks.h>
#include <ksmedia.h>
#include <mmdeviceapi.h>
#include <wrl/client.h>
#include <wrl/implements.h>

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstring>
#include <memory>
#include <thread>
#include <vector>

using Microsoft::WRL::ComPtr;
using namespace duet;

namespace {

constexpr UINT32 OutputRate = 48000;
constexpr UINT32 OutputChannels = 2;
constexpr size_t ChunkFrames = OutputRate / 100;
constexpr size_t ChunkSamples = ChunkFrames * OutputChannels;
constexpr int64_t ChunkMicroseconds = 10'000;
constexpr int64_t DataIdleMicroseconds = 30'000;
constexpr double TwoPi = 6.28318530717958647692;

struct CoTaskMemFreer {
    void operator()(void* memory) const noexcept { CoTaskMemFree(memory); }
};

class CaptureDeviceWatcher : public Microsoft::WRL::RuntimeClass<Microsoft::WRL::RuntimeClassFlags<Microsoft::WRL::ClassicCom>, IMMNotificationClient> {
public:
    HRESULT RuntimeClassInitialize()
    {
        changed_.reset(CreateEventW(nullptr, FALSE, FALSE, nullptr));
        return changed_ ? S_OK : LastError();
    }
    HANDLE Changed() const noexcept { return changed_.get(); }

    STDMETHODIMP OnDefaultDeviceChanged(EDataFlow flow, ERole role, LPCWSTR) override
    {
        if (flow == eRender && role == eConsole) SetEvent(changed_.get());
        return S_OK;
    }
    STDMETHODIMP OnDeviceAdded(LPCWSTR) override { return S_OK; }
    STDMETHODIMP OnDeviceRemoved(LPCWSTR) override { return S_OK; }
    STDMETHODIMP OnDeviceStateChanged(LPCWSTR, DWORD) override { return S_OK; }
    STDMETHODIMP OnPropertyValueChanged(LPCWSTR, const PROPERTYKEY) override { return S_OK; }

private:
    UniqueHandle changed_;
};

class PlaybackMute : public Microsoft::WRL::RuntimeClass<Microsoft::WRL::RuntimeClassFlags<Microsoft::WRL::ClassicCom>, IAudioEndpointVolumeCallback> {
public:
    HRESULT RuntimeClassInitialize(IMMDevice* device)
    {
        ComPtr<IAudioEndpointVolume> volume;
        RETURN_IF_FAILED(device->Activate(__uuidof(IAudioEndpointVolume), CLSCTX_ALL, nullptr, &volume));
        BOOL muted = FALSE;
        RETURN_IF_FAILED(volume->GetMute(&muted));
        if (muted) return S_OK;
        RETURN_IF_FAILED(volume->RegisterControlChangeNotify(this));
        volume_ = std::move(volume);
        owned_ = true;
        const HRESULT result = volume_->SetMute(TRUE, nullptr);
        if (FAILED(result)) {
            owned_ = false;
            Restore();
        }
        return result;
    }

    STDMETHODIMP OnNotify(PAUDIO_VOLUME_NOTIFICATION_DATA change) override
    {
        if (change != nullptr && !change->bMuted) owned_ = false;
        return S_OK;
    }

    void Restore() noexcept
    {
        if (!volume_) return;
        volume_->UnregisterControlChangeNotify(this);
        if (owned_.exchange(false)) volume_->SetMute(FALSE, nullptr);
        volume_.Reset();
    }

private:
    ComPtr<IAudioEndpointVolume> volume_;
    std::atomic<bool> owned_{false};
};

int16_t FloatToInt16(float value) noexcept
{
    const long scaled = std::lround(std::clamp(value, -1.0f, 1.0f) * 32767.0f);
    return static_cast<int16_t>(std::clamp(scaled, -32768L, 32767L));
}

void DownmixFrame(const BYTE* frameData, UINT32 channels, bool isFloat, float& left, float& right) noexcept
{
    const auto sample = [&](UINT32 channel) noexcept -> float {
        if (isFloat) {
            float value = 0.0f;
            std::memcpy(&value, frameData + static_cast<size_t>(channel) * sizeof(float), sizeof(float));
            return value;
        }
        int16_t value = 0;
        std::memcpy(&value, frameData + static_cast<size_t>(channel) * sizeof(int16_t), sizeof(int16_t));
        return static_cast<float>(value) / 32768.0f;
    };
    if (channels == 1) {
        left = right = sample(0);
        return;
    }
    left = sample(0);
    right = sample(1);
    constexpr float Mix = 0.70710678f;
    if (channels >= 3) {
        const float center = sample(2) * Mix;
        left += center;
        right += center;
    }
    for (UINT32 channel = 4; channel < channels; ++channel) {
        const float value = sample(channel) * Mix;
        if ((channel & 1u) == 0) left += value;
        else right += value;
    }
    left = std::clamp(left, -1.0f, 1.0f);
    right = std::clamp(right, -1.0f, 1.0f);
}

bool ValidBitrate(int32_t bitrate) noexcept
{
    return bitrate == 96000 || bitrate == 128000 || bitrate == 160000 || bitrate == 192000;
}

bool IsDeviceLost(HRESULT hr) noexcept
{
    return hr == AUDCLNT_E_DEVICE_INVALIDATED || hr == AUDCLNT_E_SERVICE_NOT_RUNNING || hr == AUDCLNT_E_RESOURCES_INVALIDATED;
}

}

struct DuetAudioCapture {
    bool aac = false;
    bool synthetic = false;
    bool muteLocal = false;
    UINT32 bitrate = 0;
    DuetAudioPacketCallback send = nullptr;
    DuetAudioEndedCallback ended = nullptr;
    UniqueHandle stopEvent;
    std::atomic<bool> stopping{false};
    std::atomic<bool> startedStreaming{false};
    std::thread worker;

    HRESULT Run()
    {
        ComScope com;
        RETURN_IF_FAILED(com.Enter(COINIT_MULTITHREADED));
        MediaFoundationScope media;
        struct ComCleanup {
            DuetAudioCapture* self;
            ~ComCleanup()
            {
                self->Disconnect();
                self->encoder_.reset();
                self->watcher_.Reset();
                self->enumerator_.Reset();
            }
        } cleanup{this};
        if (aac) {
            RETURN_IF_FAILED(media.Enter());
            encoder_ = std::make_unique<AacEncoder>();
            RETURN_IF_FAILED(encoder_->Initialize(OutputRate, OutputChannels, bitrate));
        }
        return synthetic ? RunSynthetic() : RunLoopback();
    }

private:
    HRESULT EmitPcm(const uint8_t* pcm, uint32_t size, int64_t pts)
    {
        if (stopping) return S_OK;
        if (!aac) {
            send(0, pts, pcm, static_cast<int32_t>(size));
            return S_OK;
        }
        packets_.clear();
        RETURN_IF_FAILED(encoder_->Encode(pcm, size, pts, packets_));
        for (const auto& packet : packets_) {
            if (stopping) return S_OK;
            send(packet.flags, packet.pts, packet.data.data(), static_cast<int32_t>(packet.data.size()));
        }
        return S_OK;
    }

    HRESULT RunSynthetic()
    {
        startedStreaming = true;
        int16_t chunk[ChunkSamples];
        double phase = 0.0;
        const double step = TwoPi * 440.0 / static_cast<double>(OutputRate);
        int64_t nextPts = NowMicroseconds();
        while (!stopping) {
            const int64_t remaining = nextPts - NowMicroseconds();
            if (remaining > 0 && WaitForSingleObject(stopEvent.get(), static_cast<DWORD>((remaining + 999) / 1000)) == WAIT_OBJECT_0) {
                return S_OK;
            }
            for (size_t frame = 0; frame < ChunkFrames; ++frame) {
                const auto sample = static_cast<int16_t>(std::lround(std::sin(phase) * 8000.0));
                chunk[frame * 2] = sample;
                chunk[frame * 2 + 1] = sample;
                phase += step;
                if (phase >= TwoPi) phase -= TwoPi;
            }
            RETURN_IF_FAILED(EmitPcm(reinterpret_cast<const uint8_t*>(chunk), static_cast<uint32_t>(sizeof(chunk)), nextPts));
            nextPts += ChunkMicroseconds;
            const int64_t now = NowMicroseconds();
            if (now - nextPts > 100'000) nextPts = now;
        }
        return S_OK;
    }

    HRESULT Connect()
    {
        Disconnect();
        ComPtr<IMMDevice> device;
        RETURN_IF_FAILED(enumerator_->GetDefaultAudioEndpoint(eRender, eConsole, &device));
        ComPtr<IAudioClient> client;
        RETURN_IF_FAILED(device->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr, &client));
        WAVEFORMATEX* mixFormat = nullptr;
        RETURN_IF_FAILED(client->GetMixFormat(&mixFormat));
        const std::unique_ptr<WAVEFORMATEX, CoTaskMemFreer> mix(mixFormat);

        bool floatMix = mix->wFormatTag == WAVE_FORMAT_IEEE_FLOAT;
        bool pcmMix = mix->wFormatTag == WAVE_FORMAT_PCM;
        if (mix->wFormatTag == WAVE_FORMAT_EXTENSIBLE && static_cast<size_t>(mix->cbSize) >= sizeof(WAVEFORMATEXTENSIBLE) - sizeof(WAVEFORMATEX)) {
            const auto* ext = reinterpret_cast<const WAVEFORMATEXTENSIBLE*>(mix.get());
            floatMix = ext->SubFormat == KSDATAFORMAT_SUBTYPE_IEEE_FLOAT;
            pcmMix = ext->SubFormat == KSDATAFORMAT_SUBTYPE_PCM;
        }
        if ((!floatMix || mix->wBitsPerSample != 32) && (!pcmMix || mix->wBitsPerSample != 16)) {
            return AUDCLNT_E_UNSUPPORTED_FORMAT;
        }
        if (mix->nChannels == 0 || mix->nSamplesPerSec < 8000 || mix->nSamplesPerSec > 384000) {
            return AUDCLNT_E_UNSUPPORTED_FORMAT;
        }

        constexpr REFERENCE_TIME BufferDuration = 400'000;
        HRESULT initialized = client->Initialize(AUDCLNT_SHAREMODE_SHARED,
            AUDCLNT_STREAMFLAGS_LOOPBACK | AUDCLNT_STREAMFLAGS_EVENTCALLBACK, BufferDuration, 0, mix.get(), nullptr);
        bool eventDriven = SUCCEEDED(initialized);
        if (initialized == E_INVALIDARG) {
            client.Reset();
            RETURN_IF_FAILED(device->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr, &client));
            initialized = client->Initialize(AUDCLNT_SHAREMODE_SHARED,
                AUDCLNT_STREAMFLAGS_LOOPBACK, BufferDuration, 0, mix.get(), nullptr);
        }
        RETURN_IF_FAILED(initialized);
        if (eventDriven) RETURN_IF_FAILED(client->SetEventHandle(bufferEvent_.get()));

        ComPtr<IAudioCaptureClient> capture;
        RETURN_IF_FAILED(client->GetService(IID_PPV_ARGS(&capture)));
        RETURN_IF_FAILED(client->Start());
        if (muteLocal && !stopping) {
            const HRESULT result = Microsoft::WRL::MakeAndInitialize<PlaybackMute>(&mute_, device.Get());
            if (FAILED(result)) {
                client->Stop();
                return result;
            }
        }

        client_ = client;
        capture_ = capture;
        inputRate_ = mix->nSamplesPerSec;
        inputChannels_ = mix->nChannels;
        inputFrameBytes_ = mix->nBlockAlign;
        inputFloat_ = floatMix;
        eventDriven_ = eventDriven;
        resampleBuffer_.clear();
        resamplePos_ = 0.0;
        return S_OK;
    }

    void Disconnect()
    {
        if (client_) client_->Stop();
        if (mute_) mute_->Restore();
        mute_.Reset();
        capture_.Reset();
        client_.Reset();
        resampleBuffer_.clear();
        resamplePos_ = 0.0;
    }

    void PushSamples(const BYTE* data, UINT32 numFrames, bool silent)
    {
        if (numFrames == 0) return;
        if (inputRate_ == OutputRate) {
            if (silent) {
                pending_.insert(pending_.end(), static_cast<size_t>(numFrames) * OutputChannels, int16_t{0});
                return;
            }
            pending_.reserve(pending_.size() + static_cast<size_t>(numFrames) * OutputChannels);
            for (UINT32 frame = 0; frame < numFrames; ++frame) {
                float left = 0.0f;
                float right = 0.0f;
                DownmixFrame(data + static_cast<size_t>(frame) * inputFrameBytes_, inputChannels_, inputFloat_, left, right);
                pending_.push_back(FloatToInt16(left));
                pending_.push_back(FloatToInt16(right));
            }
            return;
        }

        resampleBuffer_.reserve(resampleBuffer_.size() + static_cast<size_t>(numFrames) * OutputChannels);
        if (silent) {
            resampleBuffer_.insert(resampleBuffer_.end(), static_cast<size_t>(numFrames) * OutputChannels, 0.0f);
        } else {
            for (UINT32 frame = 0; frame < numFrames; ++frame) {
                float left = 0.0f;
                float right = 0.0f;
                DownmixFrame(data + static_cast<size_t>(frame) * inputFrameBytes_, inputChannels_, inputFloat_, left, right);
                resampleBuffer_.push_back(left);
                resampleBuffer_.push_back(right);
            }
        }
        const size_t totalFrames = resampleBuffer_.size() / OutputChannels;
        const double step = static_cast<double>(inputRate_) / static_cast<double>(OutputRate);
        while (resamplePos_ + 1.0 < static_cast<double>(totalFrames)) {
            const size_t index = static_cast<size_t>(resamplePos_);
            const float fraction = static_cast<float>(resamplePos_ - static_cast<double>(index));
            const float left = resampleBuffer_[index * 2] + (resampleBuffer_[(index + 1) * 2] - resampleBuffer_[index * 2]) * fraction;
            const float right = resampleBuffer_[index * 2 + 1] + (resampleBuffer_[(index + 1) * 2 + 1] - resampleBuffer_[index * 2 + 1]) * fraction;
            pending_.push_back(FloatToInt16(left));
            pending_.push_back(FloatToInt16(right));
            resamplePos_ += step;
        }
        const size_t consumed = (std::min)(static_cast<size_t>(resamplePos_), totalFrames);
        if (consumed > 0) {
            resampleBuffer_.erase(resampleBuffer_.begin(), resampleBuffer_.begin() + static_cast<std::ptrdiff_t>(consumed * OutputChannels));
            resamplePos_ -= static_cast<double>(consumed);
        }
    }

    HRESULT FlushPending()
    {
        while (pending_.size() >= ChunkSamples) {
            const int64_t now = NowMicroseconds();
            if (!hasEmitPts_ || now - lastEmitPts_ > 100'000 || lastEmitPts_ - now > 100'000) {
                lastEmitPts_ = now - static_cast<int64_t>((pending_.size() / OutputChannels) * 1'000'000 / OutputRate);
                hasEmitPts_ = true;
            } else {
                lastEmitPts_ += ChunkMicroseconds;
            }
            RETURN_IF_FAILED(EmitPcm(reinterpret_cast<const uint8_t*>(pending_.data()),
                static_cast<uint32_t>(ChunkSamples * sizeof(int16_t)), lastEmitPts_));
            pending_.erase(pending_.begin(), pending_.begin() + static_cast<std::ptrdiff_t>(ChunkSamples));
        }
        return S_OK;
    }

    HRESULT EmitSilenceIfIdle()
    {
        const int64_t now = NowMicroseconds();
        if (!hasEmitPts_) {
            lastEmitPts_ = now;
            hasEmitPts_ = true;
            return S_OK;
        }
        if (now - lastEmitPts_ < 20'000 || now - lastDataAt_ < DataIdleMicroseconds) return S_OK;
        if (!pending_.empty()) {
            if (pending_.size() < ChunkSamples) pending_.resize(ChunkSamples, int16_t{0});
            RETURN_IF_FAILED(FlushPending());
        }
        static const int16_t Silence[ChunkSamples]{};
        while (!stopping && now - lastEmitPts_ >= ChunkMicroseconds) {
            lastEmitPts_ = now - lastEmitPts_ > 100'000 ? now : lastEmitPts_ + ChunkMicroseconds;
            RETURN_IF_FAILED(EmitPcm(reinterpret_cast<const uint8_t*>(Silence), static_cast<uint32_t>(sizeof(Silence)), lastEmitPts_));
        }
        return S_OK;
    }

    HRESULT Drain()
    {
        for (;;) {
            UINT32 packetFrames = 0;
            RETURN_IF_FAILED(capture_->GetNextPacketSize(&packetFrames));
            if (packetFrames == 0) return S_OK;
            BYTE* data = nullptr;
            UINT32 frames = 0;
            DWORD flags = 0;
            RETURN_IF_FAILED(capture_->GetBuffer(&data, &frames, &flags, nullptr, nullptr));
            lastDataAt_ = NowMicroseconds();
            PushSamples(data, frames, (flags & AUDCLNT_BUFFERFLAGS_SILENT) != 0 || data == nullptr);
            RETURN_IF_FAILED(capture_->ReleaseBuffer(frames));
            RETURN_IF_FAILED(FlushPending());
        }
    }

    HRESULT RunLoopback()
    {
        RETURN_IF_FAILED(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, IID_PPV_ARGS(&enumerator_)));
        RETURN_IF_FAILED(Microsoft::WRL::MakeAndInitialize<CaptureDeviceWatcher>(&watcher_));
        RETURN_IF_FAILED(enumerator_->RegisterEndpointNotificationCallback(watcher_.Get()));
        struct WatchGuard {
            IMMDeviceEnumerator* enumerator;
            IMMNotificationClient* watcher;
            ~WatchGuard() { enumerator->UnregisterEndpointNotificationCallback(watcher); }
        } watchGuard{enumerator_.Get(), watcher_.Get()};

        bufferEvent_.reset(CreateEventW(nullptr, FALSE, FALSE, nullptr));
        if (!bufferEvent_) return LastError();

        RETURN_IF_FAILED(Connect());
        startedStreaming = true;
        lastEmitPts_ = NowMicroseconds();
        hasEmitPts_ = true;

        DWORD taskIndex = 0;
        struct TaskGuard {
            HANDLE handle;
            ~TaskGuard() { if (handle != nullptr) AvRevertMmThreadCharacteristics(handle); }
        } taskGuard{AvSetMmThreadCharacteristicsW(L"Pro Audio", &taskIndex)};

        int64_t disconnectedAt = 0;
        int64_t lastRetryAt = 0;
        while (!stopping) {
            if (client_) {
                const HANDLE handles[] = {stopEvent.get(), watcher_->Changed(), bufferEvent_.get()};
                const DWORD signaled = WaitForMultipleObjects(eventDriven_ ? 3u : 2u, handles, FALSE, eventDriven_ ? 10u : 5u);
                if (signaled == WAIT_OBJECT_0 || signaled == WAIT_FAILED) break;
                if (signaled == WAIT_OBJECT_0 + 1) {
                    Disconnect();
                    disconnectedAt = lastRetryAt = NowMicroseconds();
                    if (SUCCEEDED(Connect())) disconnectedAt = 0;
                } else {
                    const HRESULT drained = Drain();
                    if (IsDeviceLost(drained)) {
                        Disconnect();
                        disconnectedAt = lastRetryAt = NowMicroseconds();
                        if (SUCCEEDED(Connect())) disconnectedAt = 0;
                    } else if (FAILED(drained)) {
                        Disconnect();
                        return drained;
                    }
                }
            } else {
                const int64_t now = NowMicroseconds();
                if (now - disconnectedAt >= 5'000'000) return AUDCLNT_E_DEVICE_INVALIDATED;
                if (now - lastRetryAt >= 250'000) {
                    lastRetryAt = now;
                    if (SUCCEEDED(Connect())) disconnectedAt = 0;
                }
                if (!client_ && WaitForSingleObject(stopEvent.get(), 10) == WAIT_OBJECT_0) break;
            }
            RETURN_IF_FAILED(EmitSilenceIfIdle());
        }
        Disconnect();
        return S_OK;
    }

    ComPtr<IMMDeviceEnumerator> enumerator_;
    ComPtr<CaptureDeviceWatcher> watcher_;
    UniqueHandle bufferEvent_;
    ComPtr<IAudioClient> client_;
    ComPtr<IAudioCaptureClient> capture_;
    ComPtr<PlaybackMute> mute_;
    UINT32 inputRate_ = OutputRate;
    UINT32 inputChannels_ = OutputChannels;
    UINT32 inputFrameBytes_ = OutputChannels * sizeof(float);
    bool inputFloat_ = true;
    bool eventDriven_ = false;
    std::vector<float> resampleBuffer_;
    double resamplePos_ = 0.0;
    std::vector<int16_t> pending_;
    int64_t lastEmitPts_ = 0;
    int64_t lastDataAt_ = 0;
    bool hasEmitPts_ = false;
    std::unique_ptr<AacEncoder> encoder_;
    std::vector<AacPacket> packets_;
};

struct DuetAacEncoder {
    ComScope com;
    MediaFoundationScope media;
    AacEncoder encoder;
    std::vector<AacPacket> packets;
    UINT32 frameBytes = 0;
};

extern "C" DUET_MEDIA_API int32_t DuetAudioCaptureStart(uint32_t flags, int32_t bitrate,
    DuetAudioPacketCallback packet, DuetAudioEndedCallback ended, DuetAudioCapture** capture)
{
    if (capture == nullptr) return E_INVALIDARG;
    *capture = nullptr;
    if (packet == nullptr || ended == nullptr || (flags & ~uint32_t{DUET_AUDIO_CAPTURE_AAC | DUET_AUDIO_CAPTURE_SYNTHETIC | DUET_AUDIO_CAPTURE_MUTE_LOCAL}) != 0) {
        return E_INVALIDARG;
    }
    const bool aac = (flags & DUET_AUDIO_CAPTURE_AAC) != 0;
    if (aac && !ValidBitrate(bitrate)) return E_INVALIDARG;

    return Guard([&]() -> HRESULT {
        auto started = std::make_unique<DuetAudioCapture>();
        started->aac = aac;
        started->synthetic = (flags & DUET_AUDIO_CAPTURE_SYNTHETIC) != 0;
        started->muteLocal = (flags & DUET_AUDIO_CAPTURE_MUTE_LOCAL) != 0;
        started->bitrate = aac ? static_cast<UINT32>(bitrate) : 0;
        started->send = packet;
        started->ended = ended;
        started->stopEvent.reset(CreateEventW(nullptr, TRUE, FALSE, nullptr));
        if (!started->stopEvent) return LastError();
        started->worker = std::thread([active = started.get()] {
            const HRESULT result = Guard([&]() { return active->Run(); });
            if (FAILED(result) && !active->stopping) {
                active->ended(active->startedStreaming || IsDeviceLost(result) ? 1 : 0, result);
            }
        });
        *capture = started.release();
        return S_OK;
    });
}

extern "C" DUET_MEDIA_API void DuetAudioCaptureStop(DuetAudioCapture* capture)
{
    if (capture == nullptr) return;
    capture->stopping = true;
    SetEvent(capture->stopEvent.get());
    if (capture->worker.joinable()) capture->worker.join();
    delete capture;
}

extern "C" DUET_MEDIA_API int32_t DuetAacEncoderOpen(int32_t sampleRate, int32_t channels, int32_t bitrate, DuetAacEncoder** encoder)
{
    if (encoder == nullptr) return E_INVALIDARG;
    *encoder = nullptr;
    if ((sampleRate != 44100 && sampleRate != 48000) || (channels != 1 && channels != 2) || !ValidBitrate(bitrate)) {
        return E_INVALIDARG;
    }

    return Guard([&]() -> HRESULT {
        auto created = std::make_unique<DuetAacEncoder>();
        const HRESULT comResult = created->com.Enter(COINIT_MULTITHREADED);
        if (FAILED(comResult) && comResult != RPC_E_CHANGED_MODE) return comResult;
        RETURN_IF_FAILED(created->media.Enter());
        RETURN_IF_FAILED(created->encoder.Initialize(static_cast<UINT32>(sampleRate), static_cast<UINT32>(channels), static_cast<UINT32>(bitrate)));
        created->frameBytes = static_cast<UINT32>(channels) * 2;
        *encoder = created.release();
        return S_OK;
    });
}

extern "C" DUET_MEDIA_API int32_t DuetAacEncoderEncode(DuetAacEncoder* encoder, const uint8_t* pcm, int32_t size, int64_t ptsMicroseconds,
    DuetAudioPacketCallback packet)
{
    if (encoder == nullptr || pcm == nullptr || packet == nullptr || size <= 0 ||
        (static_cast<UINT32>(size) % encoder->frameBytes) != 0) {
        return E_INVALIDARG;
    }
    return Guard([&]() -> HRESULT {
        encoder->packets.clear();
        RETURN_IF_FAILED(encoder->encoder.Encode(pcm, static_cast<uint32_t>(size), ptsMicroseconds, encoder->packets));
        for (const auto& item : encoder->packets) {
            packet(item.flags, item.pts, item.data.data(), static_cast<int32_t>(item.data.size()));
        }
        return S_OK;
    });
}

extern "C" DUET_MEDIA_API void DuetAacEncoderClose(DuetAacEncoder* encoder)
{
    delete encoder;
}
