#include "Support.h"
#include "../shared/AacDecoder.h"

#include <audioclient.h>
#include <audiopolicy.h>
#include <avrt.h>
#include <ks.h>
#include <ksmedia.h>
#include <mmdeviceapi.h>
#include <wrl/client.h>
#include <wrl/implements.h>

#include <cmath>
#include <cstring>
#include <mutex>
#include <thread>
#include <vector>

using Microsoft::WRL::ComPtr;

namespace {

constexpr UINT32 SampleRate = 48000;
constexpr size_t RingFrames = SampleRate / 2;
constexpr double MinimumTargetMilliseconds = 20;
constexpr double MaximumTargetMilliseconds = 120;
constexpr double OverflowMilliseconds = 60;
constexpr double MaximumCorrection = 0.005;
constexpr double CorrectionPerMillisecond = 0.00025;
constexpr double RampMilliseconds = 5;

struct CoTaskMemFreer {
    void operator()(void* memory) const noexcept { CoTaskMemFree(memory); }
};

class DeviceWatcher : public Microsoft::WRL::RuntimeClass<Microsoft::WRL::RuntimeClassFlags<Microsoft::WRL::ClassicCom>, IMMNotificationClient> {
public:
    HRESULT RuntimeClassInitialize()
    {
        changed_.reset(CreateEventW(nullptr, FALSE, FALSE, nullptr));
        return changed_ ? S_OK : duet::LastError();
    }
    HANDLE Changed() const noexcept { return changed_.get(); }

    STDMETHODIMP OnDefaultDeviceChanged(EDataFlow flow, ERole role, LPCWSTR) override
    {
        if (flow == eRender && role == eConsole) {
            SetEvent(changed_.get());
        }
        return S_OK;
    }
    STDMETHODIMP OnDeviceAdded(LPCWSTR) override { return S_OK; }
    STDMETHODIMP OnDeviceRemoved(LPCWSTR) override { return S_OK; }
    STDMETHODIMP OnDeviceStateChanged(LPCWSTR, DWORD) override { return S_OK; }
    STDMETHODIMP OnPropertyValueChanged(LPCWSTR, const PROPERTYKEY) override { return S_OK; }

private:
    duet::UniqueHandle changed_;
};

}

struct DuetAudio {
    explicit DuetAudio(uint32_t flags) : muted_((flags & DUET_AUDIO_MUTED) != 0) {}

    HRESULT Open()
    {
        RETURN_IF_FAILED(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, IID_PPV_ARGS(&enumerator_)));
        RETURN_IF_FAILED(Microsoft::WRL::MakeAndInitialize<DeviceWatcher>(&watcher_));
        RETURN_IF_FAILED(enumerator_->RegisterEndpointNotificationCallback(watcher_.Get()));
        watching_ = true;
        if (muted_) {
            RETURN_IF_FAILED(CoCreateGuid(&session_));
        }
        bufferEvent_.reset(CreateEventW(nullptr, FALSE, FALSE, nullptr));
        stopEvent_.reset(CreateEventW(nullptr, TRUE, FALSE, nullptr));
        if (!bufferEvent_ || !stopEvent_) {
            return duet::LastError();
        }
        ring_.resize(RingFrames * 2);
        {
            std::lock_guard lock(mutex_);
            RETURN_IF_FAILED(Connect());
        }
        thread_ = std::thread(&DuetAudio::Render, this);
        return S_OK;
    }

    HRESULT Push(const uint8_t* data, uint32_t size)
    {
        if (size % 4 != 0) {
            return E_INVALIDARG;
        }
        const auto* samples = reinterpret_cast<const int16_t*>(data);
        size_t frames = size / 4;
        std::lock_guard lock(mutex_);
        if (frames > RingFrames - 2) {
            samples += (frames - (RingFrames - 2)) * 2;
            frames = RingFrames - 2;
        }
        if (ringFrames_ + frames > RingFrames) {
            Discard(ringFrames_ + frames - RingFrames);
        }
        for (size_t frame = 0; frame < frames; ++frame) {
            const size_t slot = (ringHead_ + ringFrames_ + frame) % RingFrames;
            ring_[slot * 2] = samples[frame * 2];
            ring_[slot * 2 + 1] = samples[frame * 2 + 1];
        }
        ringFrames_ += frames;
        if (GetTickCount64() - lastTargetChange_ > 5000 && targetMilliseconds_ > MinimumTargetMilliseconds) {
            targetMilliseconds_ = (std::max)(MinimumTargetMilliseconds, targetMilliseconds_ - 5);
            lastTargetChange_ = GetTickCount64();
        }
        if (client_ && FAILED(Fill(false))) {
            Disconnect();
            SetEvent(watcher_->Changed());
        }
        latency_.Record(queuedMilliseconds_);
        return S_OK;
    }

    DuetLatency Latency()
    {
        std::lock_guard lock(mutex_);
        return latency_.Snapshot();
    }

    void Close()
    {
        if (thread_.joinable()) {
            SetEvent(stopEvent_.get());
            thread_.join();
        }
        if (watching_) {
            enumerator_->UnregisterEndpointNotificationCallback(watcher_.Get());
        }
        std::lock_guard lock(mutex_);
        Disconnect();
    }

private:
    HRESULT Connect()
    {
        Disconnect();
        ComPtr<IMMDevice> device;
        RETURN_IF_FAILED(enumerator_->GetDefaultAudioEndpoint(eRender, eConsole, &device));
        ComPtr<IAudioClient3> client;
        RETURN_IF_FAILED(device->Activate(__uuidof(IAudioClient3), CLSCTX_ALL, nullptr, &client));
        WAVEFORMATEX* mixFormat = nullptr;
        RETURN_IF_FAILED(client->GetMixFormat(&mixFormat));
        const std::unique_ptr<WAVEFORMATEX, CoTaskMemFreer> mix(mixFormat);
        const bool floatMix = mix->wFormatTag == WAVE_FORMAT_IEEE_FLOAT ||
            (mix->wFormatTag == WAVE_FORMAT_EXTENSIBLE && reinterpret_cast<WAVEFORMATEXTENSIBLE*>(mix.get())->SubFormat == KSDATAFORMAT_SUBTYPE_IEEE_FLOAT);
        if (!floatMix || mix->wBitsPerSample != 32) {
            return AUDCLNT_E_UNSUPPORTED_FORMAT;
        }
        UINT32 defaultPeriod = 0;
        UINT32 fundamentalPeriod = 0;
        UINT32 minimumPeriod = 0;
        UINT32 maximumPeriod = 0;
        RETURN_IF_FAILED(client->GetSharedModeEnginePeriod(mix.get(), &defaultPeriod, &fundamentalPeriod, &minimumPeriod, &maximumPeriod));
        UINT32 period = (std::min)(defaultPeriod, static_cast<UINT32>((mix->nSamplesPerSec / 250 + minimumPeriod - 1) / minimumPeriod * minimumPeriod));
        const GUID* session = muted_ ? &session_ : nullptr;
        HRESULT initialized = client->InitializeSharedAudioStream(AUDCLNT_STREAMFLAGS_EVENTCALLBACK, period, mix.get(), session);
        if (initialized == AUDCLNT_E_ENGINE_PERIODICITY_LOCKED) {
            WAVEFORMATEX* engineFormat = nullptr;
            RETURN_IF_FAILED(client->GetCurrentSharedModeEnginePeriod(&engineFormat, &period));
            CoTaskMemFree(engineFormat);
            initialized = client->InitializeSharedAudioStream(AUDCLNT_STREAMFLAGS_EVENTCALLBACK, period, mix.get(), session);
        }
        RETURN_IF_FAILED(initialized);
        RETURN_IF_FAILED(client->GetBufferSize(&bufferFrames_));
        RETURN_IF_FAILED(client->SetEventHandle(bufferEvent_.get()));
        ComPtr<IAudioRenderClient> render;
        RETURN_IF_FAILED(client->GetService(IID_PPV_ARGS(&render)));
        if (muted_) {
            ComPtr<ISimpleAudioVolume> volume;
            RETURN_IF_FAILED(client->GetService(IID_PPV_ARGS(&volume)));
            RETURN_IF_FAILED(volume->SetMute(TRUE, nullptr));
        }
        RETURN_IF_FAILED(client->Start());
        client_ = client;
        render_ = render;
        periodFrames_ = period;
        outputRate_ = mix->nSamplesPerSec;
        channels_ = mix->nChannels;
        refilling_ = true;
        gain_ = 0;
        return S_OK;
    }

    void Disconnect()
    {
        if (client_) {
            client_->Stop();
        }
        render_.Reset();
        client_.Reset();
    }

    void Discard(size_t frames)
    {
        ringHead_ = (ringHead_ + frames) % RingFrames;
        ringFrames_ -= frames;
        latency_.Drop(frames);
    }

    void Render()
    {
        duet::ComScope com;
        if (FAILED(com.Enter(COINIT_MULTITHREADED))) {
            return;
        }
        DWORD taskIndex = 0;
        const HANDLE task = AvSetMmThreadCharacteristicsW(L"Pro Audio", &taskIndex);
        const HANDLE handles[] = {stopEvent_.get(), bufferEvent_.get(), watcher_->Changed()};
        for (DWORD timeout = INFINITE;;) {
            const DWORD signaled = WaitForMultipleObjects(ARRAYSIZE(handles), handles, FALSE, timeout);
            if (signaled == WAIT_OBJECT_0 || signaled == WAIT_FAILED) {
                break;
            }
            std::lock_guard lock(mutex_);
            const bool reconnect = signaled != WAIT_OBJECT_0 + 1 || !client_;
            if (FAILED(reconnect ? Connect() : Fill(true))) {
                Disconnect();
            }
            timeout = client_ ? INFINITE : 1000;
        }
        if (task != nullptr) {
            AvRevertMmThreadCharacteristics(task);
        }
    }

    double Sample(size_t channel) const
    {
        const int16_t first = ring_[ringHead_ * 2 + channel];
        const int16_t second = ring_[(ringHead_ + 1) % RingFrames * 2 + channel];
        return (first + (second - first) * position_) / 32768.0;
    }

    HRESULT Fill(bool event)
    {
        UINT32 padding = 0;
        RETURN_IF_FAILED(client_->GetCurrentPadding(&padding));
        const double available = static_cast<double>(ringFrames_) - position_;
        queuedMilliseconds_ = available * 1000.0 / SampleRate + padding * 1000.0 / outputRate_;
        smoothedMilliseconds_ += (queuedMilliseconds_ - smoothedMilliseconds_) * 0.01;
        if (refilling_ && available >= targetMilliseconds_ * SampleRate / 1000) {
            refilling_ = false;
        }
        if (!refilling_ && skip_ == 0 && queuedMilliseconds_ > targetMilliseconds_ + OverflowMilliseconds) {
            skip_ = static_cast<size_t>((queuedMilliseconds_ - targetMilliseconds_) * SampleRate / 1000);
            smoothedMilliseconds_ = targetMilliseconds_;
        }
        const double correction = refilling_ ? 0 : std::clamp((smoothedMilliseconds_ - targetMilliseconds_) * CorrectionPerMillisecond, -MaximumCorrection, MaximumCorrection);
        const double step = static_cast<double>(SampleRate) / outputRate_ * (1 + correction);
        const UINT32 starving = event && padding < periodFrames_ ? periodFrames_ - padding : 0;
        UINT32 frames = refilling_ ? starving : static_cast<UINT32>((std::min)(static_cast<double>(bufferFrames_ - padding), std::floor((available - 2) / step)));
        if (!refilling_ && frames == 0 && starving > 0) {
            refilling_ = true;
            targetMilliseconds_ = (std::min)(MaximumTargetMilliseconds, targetMilliseconds_ + 10);
            lastTargetChange_ = GetTickCount64();
            frames = starving;
        }
        if (frames == 0) {
            return S_OK;
        }
        BYTE* target = nullptr;
        RETURN_IF_FAILED(render_->GetBuffer(frames, &target));
        auto* output = reinterpret_cast<float*>(target);
        std::memset(output, 0, static_cast<size_t>(frames) * channels_ * sizeof(float));
        const double ramp = 1000.0 / (RampMilliseconds * outputRate_);
        size_t silent = 0;
        for (UINT32 frame = 0; frame < frames; ++frame, output += channels_) {
            refilling_ = refilling_ || static_cast<double>(ringFrames_) - position_ < 2;
            const double wanted = refilling_ || skip_ > 0 ? 0.0 : 1.0;
            gain_ = wanted > gain_ ? (std::min)(wanted, gain_ + ramp) : (std::max)(wanted, gain_ - ramp);
            if (!refilling_) {
                last_[0] = Sample(0);
                last_[1] = Sample(1);
                for (position_ += step; position_ >= 1 && ringFrames_ > 2; position_ -= 1) {
                    ringHead_ = (ringHead_ + 1) % RingFrames;
                    --ringFrames_;
                }
            } else {
                ++silent;
            }
            if (skip_ > 0 && gain_ == 0) {
                Discard((std::min)(skip_, ringFrames_ > 2 ? ringFrames_ - 2 : 0));
                skip_ = 0;
            }
            const float left = static_cast<float>(last_[0] * gain_);
            const float right = static_cast<float>(last_[1] * gain_);
            if (channels_ == 1) {
                output[0] = (left + right) / 2;
            } else {
                output[0] = left;
                output[1] = right;
            }
        }
        latency_.Pad(silent * SampleRate / outputRate_);
        return render_->ReleaseBuffer(frames, 0);
    }

    const bool muted_;
    GUID session_{};
    ComPtr<IMMDeviceEnumerator> enumerator_;
    ComPtr<DeviceWatcher> watcher_;
    bool watching_ = false;
    duet::UniqueHandle bufferEvent_;
    duet::UniqueHandle stopEvent_;
    std::thread thread_;

    std::mutex mutex_;
    ComPtr<IAudioClient3> client_;
    ComPtr<IAudioRenderClient> render_;
    UINT32 bufferFrames_ = 0;
    UINT32 periodFrames_ = 0;
    UINT32 outputRate_ = SampleRate;
    UINT32 channels_ = 2;
    std::vector<int16_t> ring_;
    size_t ringHead_ = 0;
    size_t ringFrames_ = 0;
    double position_ = 0;
    double gain_ = 0;
    double last_[2] = {};
    size_t skip_ = 0;
    bool refilling_ = true;
    double targetMilliseconds_ = MinimumTargetMilliseconds;
    ULONGLONG lastTargetChange_ = 0;
    double queuedMilliseconds_ = 0;
    double smoothedMilliseconds_ = 0;
    duet::LatencyMeter latency_;
};

extern "C" DUET_MEDIA_API int32_t DuetAudioOpen(uint32_t flags, DuetAudio** audio)
{
    return duet::Guard([&]() -> HRESULT {
        auto created = std::make_unique<DuetAudio>(flags);
        const HRESULT opened = created->Open();
        if (FAILED(opened)) {
            created->Close();
            return opened;
        }
        *audio = created.release();
        return S_OK;
    });
}

extern "C" DUET_MEDIA_API int32_t DuetAudioPush(DuetAudio* audio, const uint8_t* data, uint32_t size)
{
    return duet::Guard([&] { return audio->Push(data, size); });
}

extern "C" DUET_MEDIA_API int32_t DuetAudioSetProcessVolume(uint32_t pid, float volume)
{
    if (pid == 0 || !std::isfinite(volume) || volume < 0 || volume > 1) return E_INVALIDARG;
    return duet::Guard([&]() -> HRESULT {
        duet::ComScope com;
        const auto initialized = com.Enter(COINIT_MULTITHREADED);
        if (FAILED(initialized) && initialized != RPC_E_CHANGED_MODE) return initialized;
        ComPtr<IMMDeviceEnumerator> endpoints;
        RETURN_IF_FAILED(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, IID_PPV_ARGS(&endpoints)));
        ComPtr<IMMDeviceCollection> devices;
        RETURN_IF_FAILED(endpoints->EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, &devices));
        UINT count = 0;
        RETURN_IF_FAILED(devices->GetCount(&count));
        HRESULT result = S_FALSE;
        for (UINT index = 0; index < count; ++index) {
            ComPtr<IMMDevice> device;
            ComPtr<IAudioSessionManager2> manager;
            ComPtr<IAudioSessionEnumerator> sessions;
            int size = 0;
            if (FAILED(devices->Item(index, &device)) || FAILED(device->Activate(__uuidof(IAudioSessionManager2), CLSCTX_ALL, nullptr, &manager)) ||
                FAILED(manager->GetSessionEnumerator(&sessions)) || FAILED(sessions->GetCount(&size))) continue;
            for (int i = 0; i < size; ++i) {
                ComPtr<IAudioSessionControl> session;
                ComPtr<IAudioSessionControl2> control;
                ComPtr<ISimpleAudioVolume> gain;
                DWORD process = 0;
                if (FAILED(sessions->GetSession(i, &session)) || FAILED(session.As(&control)) || control->GetProcessId(&process) != S_OK ||
                    process != pid || FAILED(session.As(&gain))) continue;
                RETURN_IF_FAILED(gain->SetMasterVolume(volume, nullptr));
                result = S_OK;
            }
        }
        return result;
    });
}

extern "C" DUET_MEDIA_API int32_t DuetAudioGetLatency(DuetAudio* audio, DuetLatency* latency)
{
    *latency = audio->Latency();
    return S_OK;
}

extern "C" DUET_MEDIA_API void DuetAudioClose(DuetAudio* audio)
{
    const std::unique_ptr<DuetAudio> owned(audio);
    owned->Close();
}

struct DuetAacDecoder {
    duet::ComScope com;
    duet::MediaFoundationScope media;
    duet::AacDecoder decoder;
    std::vector<uint8_t> pcm;
};

extern "C" DUET_MEDIA_API int32_t DuetAacDecoderOpen(int32_t sampleRate, int32_t channels, const uint8_t* config, int32_t configSize,
    DuetAacDecoder** decoder)
{
    if (decoder == nullptr) return E_INVALIDARG;
    *decoder = nullptr;
    if ((sampleRate != 44100 && sampleRate != 48000) || (channels != 1 && channels != 2) || config == nullptr || configSize < 2 || configSize > 64) {
        return E_INVALIDARG;
    }
    return duet::Guard([&]() -> HRESULT {
        auto created = std::make_unique<DuetAacDecoder>();
        const HRESULT comResult = created->com.Enter(COINIT_MULTITHREADED);
        if (FAILED(comResult) && comResult != RPC_E_CHANGED_MODE) return comResult;
        RETURN_IF_FAILED(created->media.Enter());
        RETURN_IF_FAILED(created->decoder.Initialize(static_cast<UINT32>(sampleRate), static_cast<UINT32>(channels), config, static_cast<uint32_t>(configSize)));
        *decoder = created.release();
        return S_OK;
    });
}

extern "C" DUET_MEDIA_API int32_t DuetAacDecoderDecode(DuetAacDecoder* decoder, const uint8_t* data, int32_t size, int64_t ptsMicroseconds,
    DuetAudioPacketCallback pcm)
{
    if (decoder == nullptr || data == nullptr || pcm == nullptr || size <= 0) return E_INVALIDARG;
    return duet::Guard([&]() -> HRESULT {
        decoder->pcm.clear();
        RETURN_IF_FAILED(decoder->decoder.Decode(data, static_cast<uint32_t>(size), ptsMicroseconds, decoder->pcm));
        if (!decoder->pcm.empty()) pcm(0, ptsMicroseconds, decoder->pcm.data(), static_cast<int32_t>(decoder->pcm.size()));
        return S_OK;
    });
}

extern "C" DUET_MEDIA_API void DuetAacDecoderClose(DuetAacDecoder* decoder)
{
    delete decoder;
}