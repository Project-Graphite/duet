#include "Encoder.h"
#include "..\shared\H264Decoder.h"
#include "..\media\CameraLink.h"
#include "..\media\Support.h"

#include <audioclient.h>
#include <audiopolicy.h>
#include <ks.h>
#include <ksmedia.h>
#include <mmdeviceapi.h>

#include <algorithm>
#include <atomic>
#include <deque>
#include <mutex>
#include <thread>

using Microsoft::WRL::ComPtr;
using namespace duet;
using namespace duet::tools;

namespace {

LONGLONG Frequency()
{
    LARGE_INTEGER frequency;
    QueryPerformanceFrequency(&frequency);
    return frequency.QuadPart;
}

void WaitUntil(LONGLONG deadline)
{
    static const UniqueHandle timer(CreateWaitableTimerExW(nullptr, nullptr, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS));
    const LONGLONG remaining = deadline - Now();
    if (remaining > 0) {
        LARGE_INTEGER due{};
        due.QuadPart = -remaining * 10'000'000 / Frequency();
        SetWaitableTimer(timer.get(), &due, 0, nullptr, nullptr, FALSE);
        WaitForSingleObject(timer.get(), INFINITE);
    }
}

void Summarize(const wchar_t* label, std::vector<double> values)
{
    if (values.empty()) {
        std::wprintf(L"%ls: no samples\n", label);
        return;
    }
    std::sort(values.begin(), values.end());
    double total = 0;
    for (const double value : values) {
        total += value;
    }
    std::wprintf(L"%ls over %zu samples: minimum %.2f ms, median %.2f ms, average %.2f ms, 95th %.2f ms, maximum %.2f ms\n", label, values.size(),
        values.front(), values[values.size() / 2], total / static_cast<double>(values.size()), values[values.size() * 95 / 100], values.back());
}

HRESULT Prepare(UINT32 width, UINT32 height, UINT32 fps, UINT32 frames, bool noisy, std::vector<std::vector<EncodedPacket>>& encoded)
{
    Encoder encoder;
    RETURN_IF_FAILED(encoder.Initialize(width, height, fps, width * height * (noisy ? 8 : 2), noisy));
    encoded.resize(frames);
    const LONGLONG start = Now();
    for (UINT32 index = 0; index < frames; ++index) {
        RETURN_IF_FAILED(encoder.Encode(index, encoded[index]));
    }
    std::wprintf(L"encoded %u frames %ux%u in %.0f ms\n", frames, width, height, Milliseconds(Now() - start));
    return S_OK;
}

HRESULT VideoLatency(UINT32 width, UINT32 height, UINT32 fps, UINT32 seconds, bool offScreen)
{
    std::vector<std::vector<EncodedPacket>> encoded;
    RETURN_IF_FAILED(Prepare(width, height, fps, fps * seconds, false, encoded));
    DuetVideo* video = nullptr;
    RETURN_IF_FAILED(DuetVideoCreate(L"Duet latency", 320, 180, DUET_VIDEO_HIDDEN, [](void*, const DuetVideoEvent*) {}, nullptr, &video));
    if (offScreen) {
        const auto window = static_cast<HWND>(DuetVideoGetWindow(video));
        SetWindowPos(window, nullptr, -32000, -32000, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
        ShowWindow(window, SW_SHOWNOACTIVATE);
    }
    HRESULT result = S_OK;
    const LONGLONG start = Now();
    for (size_t index = 0; index < encoded.size() && SUCCEEDED(result); ++index) {
        for (const auto& packet : encoded[index]) {
            if (SUCCEEDED(result)) {
                result = DuetVideoPush(video, packet.flags, packet.pts, packet.data.data(), static_cast<uint32_t>(packet.data.size()));
            }
        }
        WaitUntil(start + Frequency() * static_cast<LONGLONG>(index + 1) / fps);
    }
    Sleep(200);
    DuetLatency latency{};
    DuetVideoGetLatency(video, &latency);
    DuetVideoDestroy(video);
    std::wprintf(L"video %ux%u at %u fps: %zu frames pushed, %llu presented (%.1f fps), %llu dropped; %ls: average %.2f ms, maximum %.2f ms\n", width, height,
        fps, encoded.size(), latency.count, static_cast<double>(latency.count) / seconds, latency.dropped,
        offScreen ? L"push to display (off-screen window, DXGI frame statistics)" : L"push to present (hidden window)", latency.averageMilliseconds,
        latency.maximumMilliseconds);
    return result;
}

HRESULT CameraLatency(const wchar_t* library, const wchar_t* name, UINT32 width, UINT32 height, UINT32 frames, UINT32 fps, bool noisy)
{
    std::vector<std::vector<EncodedPacket>> encoded;
    RETURN_IF_FAILED(Prepare(width, height, fps, frames, noisy, encoded));
    {
        H264Decoder decoder;
        RETURN_IF_FAILED(decoder.Initialize(nullptr));
        std::vector<double> decodes;
        for (const auto& packets : encoded) {
            const LONGLONG start = Now();
            for (const auto& packet : packets) {
                ComPtr<IMFSample> frame;
                RETURN_IF_FAILED(decoder.Decode(packet.flags, packet.pts, packet.data.data(), static_cast<uint32_t>(packet.data.size()), frame));
            }
            decodes.push_back(Milliseconds(Now() - start));
        }
        Summarize(L"camera software decode per frame (the decoder the camera service uses)", decodes);
    }
    std::atomic<uint32_t> negotiated{0};
    CameraLink link;
    RETURN_IF_FAILED(link.Start([&negotiated](int32_t kind, uint32_t, uint32_t, uint32_t, uint32_t rate, DWORD) {
        if (kind == DUET_CAMERA_OPENED) {
            negotiated = rate;
        }
    }, library != nullptr ? CameraTestPipeName : CameraPipeName));
    const LONGLONG opening = Now();
    ComPtr<IMFMediaSource> source;
    RETURN_IF_FAILED(library != nullptr ? OpenInProcessCamera(library, source) : OpenNamedCamera(name, false, source));
    ComPtr<IMFSourceReader> reader;
    RETURN_IF_FAILED(CreateCameraReader(source.Get(), width, height, fps, false, reader));
    std::vector<std::atomic<LONGLONG>> pushed(frames);
    std::atomic<HRESULT> pushResult{S_OK};
    std::thread pusher([&] {
        while (negotiated == 0) {
            Sleep(1);
        }
        const LONGLONG start = Now();
        for (UINT32 index = 0; index < frames && SUCCEEDED(pushResult.load()); ++index) {
            pushed[index] = Now();
            for (const auto& packet : encoded[index]) {
                if (SUCCEEDED(pushResult.load())) {
                    pushResult = link.Push(packet.flags, packet.pts, packet.data.data(), static_cast<uint32_t>(packet.data.size()));
                }
            }
            WaitUntil(start + Frequency() * (index + 1) / fps);
        }
    });
    std::vector<double> latencies;
    double firstSample = -1;
    double firstStream = -1;
    UINT32 last = 0;
    HRESULT result = S_OK;
    for (UINT32 reads = 0; SUCCEEDED(result) && last + 1 < frames && reads < frames * 4; ++reads) {
        DWORD streamIndex = 0;
        DWORD flags = 0;
        LONGLONG time = 0;
        ComPtr<IMFSample> sample;
        result = reader->ReadSample(static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM), 0, &streamIndex, &flags, &time, &sample);
        const LONGLONG arrival = Now();
        if (SUCCEEDED(result) && sample) {
            firstSample = firstSample < 0 ? Milliseconds(arrival - opening) : firstSample;
            result = InspectFrame(sample.Get(), width, [&](const BYTE* frame, size_t pitch, size_t) {
                UINT32 index = 0;
                if (ReadPattern(frame, pitch, width, height, index) && index < frames && pushed[index] != 0 && (latencies.empty() || index != last)) {
                    firstStream = firstStream < 0 ? Milliseconds(arrival - opening) : firstStream;
                    latencies.push_back(Milliseconds(arrival - pushed[index]));
                    last = index;
                }
            });
        }
    }
    pusher.join();
    std::wprintf(L"from opening the camera: first sample after %.0f ms, first decoded stream frame after %.0f ms\n", firstSample, firstStream);
    Summarize(L"camera push to delivered sample", latencies);
    return FAILED(result) ? result : pushResult.load();
}

HRESULT CheckOwnSessionMuted(IMMDevice* device)
{
    ComPtr<IAudioSessionManager2> sessions;
    RETURN_IF_FAILED(device->Activate(__uuidof(IAudioSessionManager2), CLSCTX_ALL, nullptr, &sessions));
    ComPtr<IAudioSessionEnumerator> list;
    RETURN_IF_FAILED(sessions->GetSessionEnumerator(&list));
    int count = 0;
    RETURN_IF_FAILED(list->GetCount(&count));
    HRESULT result = HRESULT_FROM_WIN32(ERROR_NOT_FOUND);
    for (int index = 0; index < count; ++index) {
        ComPtr<IAudioSessionControl> control;
        RETURN_IF_FAILED(list->GetSession(index, &control));
        ComPtr<IAudioSessionControl2> details;
        RETURN_IF_FAILED(control.As(&details));
        DWORD process = 0;
        if (FAILED(details->GetProcessId(&process)) || process != GetCurrentProcessId()) {
            continue;
        }
        ComPtr<ISimpleAudioVolume> volume;
        RETURN_IF_FAILED(control.As(&volume));
        BOOL muted = FALSE;
        RETURN_IF_FAILED(volume->GetMute(&muted));
        if (!muted) {
            return HRESULT_FROM_WIN32(ERROR_INVALID_STATE);
        }
        result = S_OK;
    }
    return result;
}

HRESULT AudioLatency(UINT32 seconds, UINT32 jitter, UINT32 burst, double drift, bool audible)
{
    ComPtr<IMMDeviceEnumerator> enumerator;
    RETURN_IF_FAILED(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, IID_PPV_ARGS(&enumerator)));
    ComPtr<IMMDevice> device;
    RETURN_IF_FAILED(enumerator->GetDefaultAudioEndpoint(eRender, eConsole, &device));
    ComPtr<IAudioClient3> engine;
    RETURN_IF_FAILED(device->Activate(__uuidof(IAudioClient3), CLSCTX_ALL, nullptr, &engine));
    WAVEFORMATEX* format = nullptr;
    RETURN_IF_FAILED(engine->GetMixFormat(&format));
    const std::unique_ptr<WAVEFORMATEX, decltype(&CoTaskMemFree)> mix(format, &CoTaskMemFree);
    UINT32 defaultPeriod = 0;
    UINT32 fundamentalPeriod = 0;
    UINT32 minimumPeriod = 0;
    UINT32 maximumPeriod = 0;
    RETURN_IF_FAILED(engine->GetSharedModeEnginePeriod(mix.get(), &defaultPeriod, &fundamentalPeriod, &minimumPeriod, &maximumPeriod));
    std::wprintf(L"device mix %u Hz, %u channels; shared engine period default %u frames, minimum %u frames\n", mix->nSamplesPerSec, mix->nChannels,
        defaultPeriod, minimumPeriod);

    ComPtr<IAudioClient> loopback;
    ComPtr<IAudioCaptureClient> capture;
    if (audible) {
        RETURN_IF_FAILED(device->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr, &loopback));
        RETURN_IF_FAILED(loopback->Initialize(AUDCLNT_SHAREMODE_SHARED, AUDCLNT_STREAMFLAGS_LOOPBACK, 2'000'000, 0, mix.get(), nullptr));
        RETURN_IF_FAILED(loopback->GetService(IID_PPV_ARGS(&capture)));
        RETURN_IF_FAILED(loopback->Start());
    }
    DuetAudio* audio = nullptr;
    RETURN_IF_FAILED(DuetAudioOpen(audible ? 0u : static_cast<uint32_t>(DUET_AUDIO_MUTED), &audio));
    HRESULT result = audible ? S_OK : CheckOwnSessionMuted(device.Get());
    if (FAILED(result)) {
        DuetAudioClose(audio);
        return result;
    }
    std::mutex mutex;
    std::deque<LONGLONG> clicks;
    std::vector<double> latencies;
    std::atomic<bool> done{false};
    std::atomic<HRESULT> captureResult{S_OK};
    std::thread listener([&] {
        const UniqueHandle timer(CreateWaitableTimerExW(nullptr, nullptr, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS));
        LARGE_INTEGER due{};
        due.QuadPart = -10'000;
        while (capture && !done && SUCCEEDED(captureResult.load())) {
            UINT32 frames = 0;
            HRESULT polled = capture->GetNextPacketSize(&frames);
            while (SUCCEEDED(polled) && frames > 0) {
                BYTE* data = nullptr;
                DWORD flags = 0;
                polled = capture->GetBuffer(&data, &frames, &flags, nullptr, nullptr);
                if (FAILED(polled)) {
                    break;
                }
                const LONGLONG arrived = Now();
                const auto* samples = reinterpret_cast<const float*>(data);
                for (UINT32 frame = 0; (flags & AUDCLNT_BUFFERFLAGS_SILENT) == 0 && frame < frames; ++frame) {
                    if (std::abs(samples[frame * mix->nChannels]) > 0.02f) {
                        std::lock_guard lock(mutex);
                        if (!clicks.empty()) {
                            latencies.push_back(Milliseconds(arrived - clicks.front()));
                            clicks.pop_front();
                        }
                        frame += mix->nSamplesPerSec / 100;
                    }
                }
                polled = capture->ReleaseBuffer(frames);
                if (SUCCEEDED(polled)) {
                    polled = capture->GetNextPacketSize(&frames);
                }
            }
            captureResult = polled;
            SetWaitableTimer(timer.get(), &due, 0, nullptr, nullptr, FALSE);
            WaitForSingleObject(timer.get(), 100);
        }
    });
    std::vector<int16_t> packet(480 * 2);
    const LONGLONG start = Now();
    LONGLONG previousPush = start;
    LONGLONG largestGap = 0;
    for (UINT32 index = 0; SUCCEEDED(result) && index < seconds * 100; ++index) {
        const bool click = audible && index % 50 == 25;
        for (size_t sample = 0; sample < packet.size(); ++sample) {
            packet[sample] = click && sample < 96 ? 1500 : 0;
        }
        if (click) {
            std::lock_guard lock(mutex);
            clicks.push_back(Now());
        }
        largestGap = (std::max)(largestGap, Now() - previousPush);
        previousPush = Now();
        result = DuetAudioPush(audio, reinterpret_cast<const uint8_t*>(packet.data()), static_cast<uint32_t>(packet.size() * sizeof(int16_t)));
        if ((index + 1) % 500 == 0) {
            DuetLatency progress{};
            DuetAudioGetLatency(audio, &progress);
            std::wprintf(L"  %3u s: queued %.1f ms, %llu frames dropped, %llu padded so far\n", (index + 1) / 100, progress.lastMilliseconds, progress.dropped,
                progress.padded);
        }
        const double due = static_cast<double>((index / burst + 1) * burst) / 100.0 / (1.0 + drift / 1'000'000.0);
        WaitUntil(start + static_cast<LONGLONG>(due * static_cast<double>(Frequency())) + (jitter > 0 ? Frequency() * (std::rand() % jitter) / 1000 : 0));
    }
    Sleep(200);
    done = true;
    listener.join();
    if (SUCCEEDED(result)) {
        result = captureResult.load();
    }
    DuetLatency latency{};
    DuetAudioGetLatency(audio, &latency);
    DuetAudioClose(audio);
    if (loopback) {
        loopback->Stop();
        Summarize(L"audio push to loopback packet available (upper bound of push to engine mix)", latencies);
    }
    std::wprintf(L"%ls session; largest gap between pushes %.2f ms\n", audible ? L"audible" : L"muted", Milliseconds(largestGap));
    std::wprintf(L"audio queued (ring + device padding + stream latency): average %.2f ms, maximum %.2f ms, last %.2f ms; %llu frames dropped, %llu padded\n",
        latency.averageMilliseconds, latency.maximumMilliseconds, latency.lastMilliseconds, latency.dropped, latency.padded);
    return result;
}

}
int wmain(int argc, wchar_t** argv)
{
    if (argc < 2) {
        std::wprintf(L"usage: DuetLatency video [--width W] [--height H] [--fps F] [--seconds S] [--off-screen] | camera [--dll path | --name device] [--width W] [--height H] [--fps 30|60] [--frames N] [--noisy] | audio [--seconds S] [--jitter milliseconds] [--burst packets] [--drift ppm] [--audible]\n");
        return 2;
    }
    ComScope com;
    MediaFoundationScope mediaFoundation;
    HRESULT result = com.Enter(COINIT_MULTITHREADED);
    if (SUCCEEDED(result)) {
        result = mediaFoundation.Enter();
    }
    const UINT32 width = Number(argc, argv, L"--width", 1920);
    const UINT32 height = Number(argc, argv, L"--height", 1080);
    if (SUCCEEDED(result) && wcscmp(argv[1], L"video") == 0) {
        result = VideoLatency(width, height, Number(argc, argv, L"--fps", 60), Number(argc, argv, L"--seconds", 10), Flag(argc, argv, L"--off-screen"));
    } else if (SUCCEEDED(result) && wcscmp(argv[1], L"camera") == 0) {
        result = CameraLatency(Option(argc, argv, L"--dll", nullptr), Option(argc, argv, L"--name", CameraDeviceName), width, height, Number(argc, argv, L"--frames", 300),
            Number(argc, argv, L"--fps", 30), Flag(argc, argv, L"--noisy"));
    } else if (SUCCEEDED(result)) {
        result = AudioLatency(Number(argc, argv, L"--seconds", 10), Number(argc, argv, L"--jitter", 0), (std::max)(Number(argc, argv, L"--burst", 1), 1u),
            _wtof(Option(argc, argv, L"--drift", L"0")), Flag(argc, argv, L"--audible"));
    }
    return Report(result);
}
