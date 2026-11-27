#include "Tools.h"

#include <mfapi.h>

#include <algorithm>

using Microsoft::WRL::ComPtr;
using namespace duet;
using namespace duet::tools;

namespace {

HRESULT OpenCamera(int argc, wchar_t** argv, ComPtr<IMFMediaSource>& source)
{
    const wchar_t* library = Option(argc, argv, L"--dll", nullptr);
    return library != nullptr ? OpenInProcessCamera(library, source)
                              : OpenNamedCamera(Option(argc, argv, L"--name", CameraDeviceName), Flag(argc, argv, L"--shared"), source);
}
HRESULT List()
{
    IMFActivate** devices = nullptr;
    UINT32 count = 0;
    RETURN_IF_FAILED(ListCameras(&devices, count));
    std::wprintf(L"%u video capture sources\n", count);
    for (UINT32 index = 0; index < count; ++index) {
        wchar_t* friendlyName = nullptr;
        wchar_t* link = nullptr;
        UINT32 length = 0;
        devices[index]->GetAllocatedString(MF_DEVSOURCE_ATTRIBUTE_FRIENDLY_NAME, &friendlyName, &length);
        devices[index]->GetAllocatedString(MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_SYMBOLIC_LINK, &link, &length);
        std::wprintf(L"  %ls\n    %ls\n", friendlyName != nullptr ? friendlyName : L"?", link != nullptr ? link : L"?");
        CoTaskMemFree(friendlyName);
        CoTaskMemFree(link);
        devices[index]->Release();
    }
    CoTaskMemFree(devices);
    return S_OK;
}

HRESULT Read(int argc, wchar_t** argv)
{
    const UINT32 width = Number(argc, argv, L"--width", 1280);
    const UINT32 height = Number(argc, argv, L"--height", 720);
    const UINT32 frames = Number(argc, argv, L"--frames", 150);
    const UINT32 fps = Number(argc, argv, L"--fps", 30);
    const UINT32 minimumStream = Number(argc, argv, L"--expect-stream", 0);
    const UINT32 minimumVideo = Number(argc, argv, L"--expect-video", 0);
    const bool expectsVideo = Option(argc, argv, L"--expect-video", nullptr) != nullptr;
    const LONGLONG opening = Now();
    ComPtr<IMFMediaSource> source;
    RETURN_IF_FAILED(OpenCamera(argc, argv, source));
    const LONGLONG activated = Now();
    if (Flag(argc, argv, L"--allocator")) {
        ComPtr<IMFSampleAllocatorControl> control;
        RETURN_IF_FAILED(source.As(&control));
        ComPtr<IMFVideoSampleAllocatorEx> allocator;
        RETURN_IF_FAILED(MFCreateVideoSampleAllocatorEx(IID_PPV_ARGS(&allocator)));
        RETURN_IF_FAILED(control->SetDefaultAllocator(0, allocator.Get()));
    }
    ComPtr<IMFSourceReader> reader;
    RETURN_IF_FAILED(CreateCameraReader(source.Get(), width, height, fps, Flag(argc, argv, L"--shared"), reader));
    const LONGLONG ready = Now();
    UINT32 counts[4] = {};
    UINT32 backwards = 0;
    UINT32 skipped = 0;
    UINT32 first = 0;
    UINT32 last = 0;
    bool seen = false;
    LONGLONG previousTime = -1;
    UINT32 timeErrors = 0;
    UINT32 durationErrors = 0;
    LONGLONG maximumGap = 0;
    LONGLONG previousArrival = 0;
    LONGLONG firstSample = 0;
    LONGLONG firstFrame = 0;
    LONGLONG lastFrame = 0;
    UINT32 framesAfterStart = 0;
    for (UINT32 read = 0; read < frames;) {
        DWORD streamIndex = 0;
        DWORD flags = 0;
        LONGLONG time = 0;
        ComPtr<IMFSample> sample;
        RETURN_IF_FAILED(reader->ReadSample(static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM), 0, &streamIndex, &flags, &time, &sample));
        if (flags & MF_SOURCE_READERF_ERROR) {
            return E_FAIL;
        }
        if (!sample) {
            continue;
        }
        ++read;
        const LONGLONG arrival = Now();
        maximumGap = previousArrival != 0 ? (std::max)(maximumGap, arrival - previousArrival) : 0;
        previousArrival = arrival;
        firstSample = firstSample != 0 ? firstSample : arrival;
        timeErrors += time <= previousTime ? 1 : 0;
        LONGLONG duration = 0;
        durationErrors += FAILED(sample->GetSampleDuration(&duration)) || duration != 10'000'000 / fps ? 1 : 0;
        previousTime = time;
        FrameKind kind = FrameKind::Unrecognised;
        UINT32 index = 0;
        RETURN_IF_FAILED(InspectFrame(sample.Get(), width, [&](const BYTE* frame, size_t pitch, size_t length) {
            kind = Classify(frame, pitch, length, width, height, index);
        }));
        ++counts[static_cast<size_t>(kind)];
        if (kind == FrameKind::Pattern || kind == FrameKind::Video) {
            firstFrame = firstFrame != 0 ? firstFrame : arrival;
            lastFrame = arrival;
            ++framesAfterStart;
        }
        if (kind == FrameKind::Pattern) {
            if (seen && index < last) {
                ++backwards;
            } else if (seen && index > last + 1) {
                skipped += index - last - 1;
            }
            first = seen ? first : index;
            last = index;
            seen = true;
        }
    }
    const UINT32 placeholder = counts[static_cast<size_t>(FrameKind::Placeholder)];
    const UINT32 pattern = counts[static_cast<size_t>(FrameKind::Pattern)];
    const UINT32 video = counts[static_cast<size_t>(FrameKind::Video)];
    const UINT32 unrecognised = counts[static_cast<size_t>(FrameKind::Unrecognised)];
    const auto since = [opening](LONGLONG moment) { return moment != 0 ? Milliseconds(moment - opening) : -1.0; };
    const double framesPerSecond = framesAfterStart > 1 ? (framesAfterStart - 1) * 1000.0 / Milliseconds(lastFrame - firstFrame) : 0.0;
    const bool passed = timeErrors == 0 && durationErrors == 0 && unrecognised == 0 && (!expectsVideo || video >= minimumVideo) &&
        (expectsVideo || video == 0) && pattern >= minimumStream;
    std::wprintf(L"%u frames %ux%u: %u placeholder, %u pattern, %u video, %u unrecognised; %.1f fps over non-placeholder frames\n", frames, width, height,
        placeholder, pattern, video, unrecognised, framesPerSecond);
    std::wprintf(L"camera activated after %.0f ms, reader ready after %.0f ms, first sample after %.0f ms, first non-placeholder frame after %.0f ms\n",
        since(activated), since(ready), since(firstSample), since(firstFrame));
    std::wprintf(L"pattern indices %u..%u, %u skipped, %u backwards; maximum gap between samples %.0f ms; %u non-increasing timestamps, %u wrong durations\n", first, last,
        skipped, backwards, Milliseconds(maximumGap), timeErrors, durationErrors);
    std::wprintf(L"RESULT pass=%d width=%u height=%u frames=%u placeholder=%u pattern=%u video=%u unrecognised=%u activate_ms=%.0f reader_ms=%.0f "
                 L"first_sample_ms=%.0f first_frame_ms=%.0f fps=%.2f max_gap_ms=%.0f timestamp_errors=%u duration_errors=%u pattern_skipped=%u pattern_backwards=%u\n",
        passed ? 1 : 0, width, height, frames, placeholder, pattern, video, unrecognised, since(activated), since(ready), since(firstSample),
        since(firstFrame), framesPerSecond, Milliseconds(maximumGap), timeErrors, durationErrors, skipped, backwards);
    return passed ? S_OK : E_FAIL;
}

}
int wmain(int argc, wchar_t** argv)
{
    if (argc < 2) {
        std::wprintf(L"usage: DuetCameraClient list | read [--dll path [--allocator]] [--name text] [--shared] [--width W] [--height H] [--fps 30|60] [--frames N] [--expect-stream N] [--expect-video N]\n");
        return 2;
    }
    ComScope com;
    MediaFoundationScope mediaFoundation;
    HRESULT result = com.Enter(COINIT_MULTITHREADED);
    if (SUCCEEDED(result)) {
        result = mediaFoundation.Enter();
    }
    if (SUCCEEDED(result)) {
        result = wcscmp(argv[1], L"list") == 0 ? List() : Read(argc, argv);
    }
    return Report(result);
}
