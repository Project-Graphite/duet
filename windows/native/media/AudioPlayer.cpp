#include "Support.h"

#include <audioclient.h>
#include <avrt.h>
#include <ks.h>
#include <ksmedia.h>
#include <mmdeviceapi.h>
#include <wrl/client.h>

#include <cstring>
#include <mutex>
#include <thread>
#include <vector>

using Microsoft::WRL::ComPtr;

namespace {

constexpr UINT32 SampleRate = 48000;
constexpr size_t MinimumTargetFrames = SampleRate * 20 / 1000;
constexpr size_t MaximumTargetFrames = SampleRate * 120 / 1000;
constexpr UINT32 AllowanceFrames = SampleRate * 20 / 1000;
constexpr size_t RingFrames = SampleRate / 2;

struct CoTaskMemFreer {
    void operator()(void* memory) const noexcept { CoTaskMemFree(memory); }
};

}

struct DuetAudio {
    HRESULT Open()
    {
        ComPtr<IMMDeviceEnumerator> enumerator;
        RETURN_IF_FAILED(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, IID_PPV_ARGS(&enumerator)));
        ComPtr<IMMDevice> device;
        RETURN_IF_FAILED(enumerator->GetDefaultAudioEndpoint(eRender, eConsole, &device));
        RETURN_IF_FAILED(device->Activate(__uuidof(IAudioClient3), CLSCTX_ALL, nullptr, &client_));
        WAVEFORMATEX* mixFormat = nullptr;
        RETURN_IF_FAILED(client_->GetMixFormat(&mixFormat));
        const std::unique_ptr<WAVEFORMATEX, CoTaskMemFreer> mix(mixFormat);
        const bool floatMix = mix->wFormatTag == WAVE_FORMAT_IEEE_FLOAT ||
            (mix->wFormatTag == WAVE_FORMAT_EXTENSIBLE && reinterpret_cast<WAVEFORMATEXTENSIBLE*>(mix.get())->SubFormat == KSDATAFORMAT_SUBTYPE_IEEE_FLOAT);
        if (floatMix && mix->wBitsPerSample == 32 && mix->nSamplesPerSec % SampleRate == 0 && mix->nChannels >= 2) {
            UINT32 defaultPeriod = 0;
            UINT32 fundamentalPeriod = 0;
            UINT32 minimumPeriod = 0;
            UINT32 maximumPeriod = 0;
            RETURN_IF_FAILED(client_->GetSharedModeEnginePeriod(mix.get(), &defaultPeriod, &fundamentalPeriod, &minimumPeriod, &maximumPeriod));
            periodFrames_ = (std::min)(defaultPeriod, static_cast<UINT32>((mix->nSamplesPerSec / 250 + minimumPeriod - 1) / minimumPeriod * minimumPeriod));
            HRESULT initialized = client_->InitializeSharedAudioStream(AUDCLNT_STREAMFLAGS_EVENTCALLBACK, periodFrames_, mix.get(), nullptr);
            if (initialized == AUDCLNT_E_ENGINE_PERIODICITY_LOCKED) {
                WAVEFORMATEX* engineFormat = nullptr;
                RETURN_IF_FAILED(client_->GetCurrentSharedModeEnginePeriod(&engineFormat, &periodFrames_));
                CoTaskMemFree(engineFormat);
                initialized = client_->InitializeSharedAudioStream(AUDCLNT_STREAMFLAGS_EVENTCALLBACK, periodFrames_, mix.get(), nullptr);
            }
            RETURN_IF_FAILED(initialized);
            floatOutput_ = true;
            channels_ = mix->nChannels;
            ratio_ = mix->nSamplesPerSec / SampleRate;
        } else {
            const WAVEFORMATEX format{WAVE_FORMAT_PCM, 2, SampleRate, SampleRate * 4, 4, 16, 0};
            RETURN_IF_FAILED(client_->Initialize(AUDCLNT_SHAREMODE_SHARED,
                AUDCLNT_STREAMFLAGS_EVENTCALLBACK | AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY, 0, 0, &format, nullptr));
            REFERENCE_TIME period = 0;
            RETURN_IF_FAILED(client_->GetDevicePeriod(&period, nullptr));
            periodFrames_ = static_cast<UINT32>(period * SampleRate / 10'000'000);
        }
        RETURN_IF_FAILED(client_->GetBufferSize(&bufferFrames_));
        REFERENCE_TIME streamLatency = 0;
        RETURN_IF_FAILED(client_->GetStreamLatency(&streamLatency));
        streamLatencyMilliseconds_ = static_cast<double>(streamLatency) / 10'000.0;
        bufferEvent_.reset(CreateEventW(nullptr, FALSE, FALSE, nullptr));
        stopEvent_.reset(CreateEventW(nullptr, TRUE, FALSE, nullptr));
        if (!bufferEvent_ || !stopEvent_) {
            return duet::LastError();
        }
        RETURN_IF_FAILED(client_->SetEventHandle(bufferEvent_.get()));
        RETURN_IF_FAILED(client_->GetService(IID_PPV_ARGS(&render_)));
        ring_.resize(RingFrames * 2);
        RETURN_IF_FAILED(client_->Start());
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
        RETURN_IF_FAILED(renderResult_);
        if (frames > RingFrames) {
            samples += (frames - RingFrames) * 2;
            frames = RingFrames;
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
        if (!floatOutput_) RETURN_IF_FAILED(Fill(false));
        const size_t queued = ringFrames_ + devicePadding_;
        if (GetTickCount64() - lastTargetChange_ > 5000 && targetFrames_ > MinimumTargetFrames) {
            targetFrames_ -= SampleRate / 200;
            lastTargetChange_ = GetTickCount64();
        }
        if (!refilling_ && queued > targetFrames_ + AllowanceFrames) {
            Discard((std::min)(ringFrames_, queued - targetFrames_));
        }
        latency_.Record(static_cast<double>(ringFrames_ + devicePadding_) * 1000.0 / SampleRate + streamLatencyMilliseconds_);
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
        if (client_) {
            client_->Stop();
        }
    }

private:
    void Discard(size_t frames)
    {
        ringHead_ = (ringHead_ + frames) % RingFrames;
        ringFrames_ -= frames;
        latency_.Drop(frames);
    }

    void Render()
    {
        duet::ComScope com;
        HRESULT result = com.Enter(COINIT_MULTITHREADED);
        DWORD taskIndex = 0;
        const HANDLE task = AvSetMmThreadCharacteristicsW(L"Pro Audio", &taskIndex);
        const HANDLE handles[] = {stopEvent_.get(), bufferEvent_.get()};
        while (SUCCEEDED(result) && WaitForMultipleObjects(2, handles, FALSE, INFINITE) == WAIT_OBJECT_0 + 1) {
            std::lock_guard lock(mutex_);
            result = Fill(true);
        }
        if (task != nullptr) {
            AvRevertMmThreadCharacteristics(task);
        }
        std::lock_guard lock(mutex_);
        renderResult_ = FAILED(result) ? result : HRESULT_FROM_WIN32(ERROR_CANCELLED);
    }

    HRESULT Fill(bool event)
    {
        UINT32 padding = 0;
        RETURN_IF_FAILED(client_->GetCurrentPadding(&padding));
        if (event && padding == 0 && !refilling_) {
            refilling_ = true;
            latency_.Pad(periodFrames_ / ratio_);
            targetFrames_ = (std::min)(targetFrames_ + SampleRate / 100, MaximumTargetFrames);
            lastTargetChange_ = GetTickCount64();
        }
        if (refilling_ && ringFrames_ >= targetFrames_) {
            refilling_ = false;
        }
        devicePadding_ = padding / ratio_;
        const UINT32 frames = refilling_ ? 0 : static_cast<UINT32>((std::min)(size_t{(bufferFrames_ - padding) / ratio_}, ringFrames_));
        if (frames == 0) {
            return S_OK;
        }
        BYTE* target = nullptr;
        RETURN_IF_FAILED(render_->GetBuffer(frames * ratio_, &target));
        if (floatOutput_) {
            std::memset(target, 0, frames * ratio_ * channels_ * sizeof(float));
        }
        for (UINT32 frame = 0; frame < frames; ++frame) {
            const int16_t* input = &ring_[(ringHead_ + frame) % RingFrames * 2];
            if (floatOutput_) {
                for (UINT32 step = 1; step <= ratio_; ++step) {
                    auto* output = reinterpret_cast<float*>(target) + ((frame * ratio_) + step - 1) * channels_;
                    for (UINT32 channel = 0; channel < 2; ++channel) {
                        output[channel] = (previous_[channel] + (input[channel] - previous_[channel]) * static_cast<float>(step) / ratio_) / 32768.0f;
                    }
                }
                previous_[0] = input[0];
                previous_[1] = input[1];
            } else {
                std::memcpy(reinterpret_cast<int16_t*>(target) + frame * 2, input, 2 * sizeof(int16_t));
            }
        }
        ringHead_ = (ringHead_ + frames) % RingFrames;
        ringFrames_ -= frames;
        devicePadding_ += frames;
        return render_->ReleaseBuffer(frames * ratio_, 0);
    }
    ComPtr<IAudioClient3> client_;
    ComPtr<IAudioRenderClient> render_;
    UINT32 bufferFrames_ = 0;
    UINT32 periodFrames_ = 0;
    UINT32 channels_ = 2;
    UINT32 ratio_ = 1;
    float previous_[2] = {};
    bool floatOutput_ = false;
    double streamLatencyMilliseconds_ = 0;
    duet::UniqueHandle bufferEvent_;
    duet::UniqueHandle stopEvent_;
    std::thread thread_;

    std::mutex mutex_;
    std::vector<int16_t> ring_;
    size_t ringHead_ = 0;
    size_t ringFrames_ = 0;
    bool refilling_ = true;
    size_t targetFrames_ = MinimumTargetFrames;
    ULONGLONG lastTargetChange_ = 0;
    size_t devicePadding_ = 0;
    HRESULT renderResult_ = S_OK;
    duet::LatencyMeter latency_;
};

extern "C" DUET_MEDIA_API int32_t DuetAudioOpen(DuetAudio** audio)
{
    return duet::Guard([&]() -> HRESULT {
        auto created = std::make_unique<DuetAudio>();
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
