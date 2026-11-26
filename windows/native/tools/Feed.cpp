#include "Encoder.h"
#include "..\media\CameraLink.h"
#include "..\media\Support.h"

#include <mfvirtualcamera.h>

#include <atomic>
#include <functional>
#include <random>
#include <thread>

using namespace duet;
using namespace duet::tools;

namespace {

struct CameraState {
    std::atomic<uint32_t> generation{0};
    std::atomic<uint32_t> size{0};
    std::atomic<bool> opened{false};
    std::atomic<bool> keyFrameNeeded{false};

    void Handle(int32_t kind, uint32_t client, uint32_t width, uint32_t height, DWORD process)
    {
        DWORD session = MAXDWORD;
        ProcessIdToSessionId(process, &session);
        std::wprintf(L"%10llu camera client %u (process %lu, session %lu): %ls %ux%u\n", GetTickCount64(), client, process, session,
            kind == DUET_CAMERA_OPENED ? L"opened" : kind == DUET_CAMERA_CLOSED ? L"closed" : L"key frame needed", width, height);
        if (kind == DUET_CAMERA_OPENED) {
            size = (width << 16) | height;
            opened = true;
            ++generation;
        } else if (kind == DUET_CAMERA_CLOSED) {
            opened = false;
        } else {
            keyFrameNeeded = true;
        }
    }
};

void WaitUntil(LONGLONG deadline)
{
    while (Now() < deadline) {
        Sleep(1);
    }
}

LONGLONG Ticks(UINT32 milliseconds)
{
    LARGE_INTEGER frequency;
    QueryPerformanceFrequency(&frequency);
    return frequency.QuadPart * milliseconds / 1000;
}

HRESULT RunWindow(UINT32 width, UINT32 height, UINT32 fps, UINT32 seconds, bool focus)
{
    struct Flags {
        std::atomic<bool> closed{false};
        std::atomic<bool> keyFrameNeeded{false};
    } flags;
    DuetVideo* video = nullptr;
    RETURN_IF_FAILED(DuetVideoCreate(L"Duet feed", focus ? static_cast<int32_t>(width) : 320, focus ? static_cast<int32_t>(height) : 180, focus ? 0u : DUET_VIDEO_SHOW_INACTIVE,
        [](void* context, const DuetVideoEvent* event) {
            auto* state = static_cast<Flags*>(context);
            std::wprintf(L"event kind=%d code=%d x=%.3f y=%.3f modifiers=%u\n", event->kind, event->code, event->x, event->y, event->modifiers);
            if (event->kind == DUET_VIDEO_CLOSE) {
                state->closed = true;
            } else if (event->kind == DUET_VIDEO_KEY_FRAME_NEEDED) {
                state->keyFrameNeeded = true;
            }
        },
        &flags, &video));
    Encoder encoder;
    HRESULT result = encoder.Initialize(width, height, fps, width * height * 4);
    const LONGLONG start = Now();
    for (UINT32 index = 0; SUCCEEDED(result) && !flags.closed && index < seconds * fps; ++index) {
        if (flags.keyFrameNeeded.exchange(false)) {
            result = encoder.ForceKeyFrame();
        }
        std::vector<EncodedPacket> packets;
        if (SUCCEEDED(result)) {
            result = encoder.Encode(index, packets);
        }
        for (const auto& packet : packets) {
            if (SUCCEEDED(result)) {
                result = DuetVideoPush(video, packet.flags, packet.pts, packet.data.data(), static_cast<uint32_t>(packet.data.size()));
            }
        }
        WaitUntil(start + Ticks(1000) * (index + 1) / fps);
    }
    DuetLatency latency{};
    DuetVideoGetLatency(video, &latency);
    std::wprintf(L"push to display (DXGI frame statistics): last %.2f ms, average %.2f ms, maximum %.2f ms over %llu frames, %llu dropped\n", latency.lastMilliseconds,
        latency.averageMilliseconds, latency.maximumMilliseconds, latency.count, latency.dropped);
    DuetVideoDestroy(video);
    return result;
}

HRESULT SendMalformed(CameraLink& link, uint32_t generation)
{
    std::mt19937 random(generation);
    std::vector<uint8_t> noise(5000);
    for (auto& value : noise) {
        value = static_cast<uint8_t>(random());
    }
    uint8_t header[PacketHeaderSize] = {};
    switch (generation) {
    case 1:
        std::wprintf(L"%10llu sending invalid flags\n", GetTickCount64());
        header[0] = 0xFF;
        return link.Send({{header, sizeof header}});
    case 2:
        std::wprintf(L"%10llu sending oversized length\n", GetTickCount64());
        WriteBigEndian32(header + 9, 0xFFFFFFFF);
        return link.Send({{header, sizeof header}});
    case 3:
        std::wprintf(L"%10llu sending a truncated packet, stalling 3 s, then noise as a key frame\n", GetTickCount64());
        WriteBigEndian32(header + 9, 1000);
        RETURN_IF_FAILED(link.Send({{header, sizeof header}, {noise.data(), 10}}));
        Sleep(3000);
        RETURN_IF_FAILED(link.Send({{noise.data(), 990}}));
        return link.Push(PacketKeyFrame, 0, noise.data(), static_cast<uint32_t>(noise.size()));
    }
    return S_FALSE;
}

HRESULT WriteStream(UINT32 width, UINT32 height, UINT32 fps, UINT32 seconds, const wchar_t* path)
{
    if (path == nullptr) {
        return E_INVALIDARG;
    }
    const UniqueHandle file(CreateFileW(path, GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr));
    if (file.get() == INVALID_HANDLE_VALUE) {
        return LastError();
    }
    const auto write = [&file](const void* data, DWORD size) {
        DWORD written = 0;
        if (!WriteFile(file.get(), data, size, &written, nullptr)) {
            return LastError();
        }
        return written == size ? S_OK : HRESULT_FROM_WIN32(ERROR_WRITE_FAULT);
    };
    Encoder encoder;
    RETURN_IF_FAILED(encoder.Initialize(width, height, fps, width * height * 2));
    size_t packets = 0;
    for (UINT32 index = 0; index < seconds * fps; ++index) {
        std::vector<EncodedPacket> encoded;
        RETURN_IF_FAILED(encoder.Encode(index, encoded));
        for (const auto& packet : encoded) {
            uint8_t header[PacketHeaderSize];
            header[0] = packet.flags;
            WriteBigEndian64(header + 1, packet.pts);
            WriteBigEndian32(header + 9, static_cast<uint32_t>(packet.data.size()));
            RETURN_IF_FAILED(write(header, sizeof header));
            RETURN_IF_FAILED(write(packet.data.data(), static_cast<DWORD>(packet.data.size())));
            ++packets;
        }
    }
    std::wprintf(L"wrote %zu packets (%u frames %ux%u at %u fps, key frame every second) to %ls\n", packets, seconds * fps, width, height, fps, path);
    return S_OK;
}

HRESULT HoldDevice(UINT32 seconds)
{
    if (!SupportsVirtualCamera()) {
        return HRESULT_FROM_WIN32(ERROR_NOT_SUPPORTED);
    }
    Microsoft::WRL::ComPtr<IMFVirtualCamera> device;
    RETURN_IF_FAILED(MFCreateVirtualCamera(MFVirtualCameraType_SoftwareCameraSource, MFVirtualCameraLifetime_Session, MFVirtualCameraAccess_CurrentUser, L"Duet",
        CameraSourceId, nullptr, 0, &device));
    RETURN_IF_FAILED(device->Start(nullptr));
    std::wprintf(L"virtual camera device held for %u s without a pipe\n", seconds);
    Sleep(seconds * 1000);
    const HRESULT removed = device->Remove();
    const HRESULT shutdown = device->Shutdown();
    return FAILED(removed) ? removed : shutdown;
}

HRESULT RunCamera(bool virtualCamera, bool malformed, UINT32 fps, UINT32 seconds)
{
    if (virtualCamera && malformed) {
        return E_INVALIDARG;
    }
    CameraState state;
    CameraLink link;
    DuetCamera* camera = nullptr;
    std::function<HRESULT(const EncodedPacket&)> push;
    if (virtualCamera) {
        RETURN_IF_FAILED(DuetCameraStart(L"Duet", [](void* context, int32_t kind, uint32_t client, uint32_t width, uint32_t height) {
            static_cast<CameraState*>(context)->Handle(kind, client, width, height, 0);
        }, &state, &camera));
        push = [camera](const EncodedPacket& packet) { return DuetCameraPush(camera, packet.flags, packet.pts, packet.data.data(), static_cast<uint32_t>(packet.data.size())); };
        std::wprintf(L"virtual camera started\n");
    } else {
        RETURN_IF_FAILED(link.Start([&state](int32_t kind, uint32_t client, uint32_t width, uint32_t height, DWORD process) {
            state.Handle(kind, client, width, height, process);
        }));
        push = [&link](const EncodedPacket& packet) { return link.Push(packet.flags, packet.pts, packet.data.data(), static_cast<uint32_t>(packet.data.size())); };
        std::wprintf(L"pipe listening\n");
    }
    Encoder encoder;
    uint32_t streaming = 0;
    UINT32 index = 0;
    ULONGLONG openedAt = 0;
    bool malformedSent = false;
    HRESULT result = S_OK;
    const ULONGLONG end = GetTickCount64() + seconds * 1000ull;
    LONGLONG next = Now();
    while (SUCCEEDED(result) && GetTickCount64() < end) {
        if (!state.opened) {
            Sleep(5);
            next = Now();
            continue;
        }
        if (streaming != state.generation) {
            streaming = state.generation;
            index = 0;
            openedAt = GetTickCount64();
            malformedSent = false;
            result = encoder.Initialize(state.size >> 16, state.size & 0xFFFF, fps, (state.size >> 16) * (state.size & 0xFFFF) * 2);
        }
        if (SUCCEEDED(result) && malformed && !malformedSent && GetTickCount64() - openedAt > 1500) {
            malformedSent = true;
            result = SendMalformed(link, streaming);
            next = Now();
            continue;
        }
        if (SUCCEEDED(result) && state.keyFrameNeeded.exchange(false)) {
            result = encoder.ForceKeyFrame();
        }
        std::vector<EncodedPacket> packets;
        if (SUCCEEDED(result)) {
            result = encoder.Encode(index++, packets);
        }
        for (const auto& packet : packets) {
            if (SUCCEEDED(result)) {
                result = push(packet);
            }
        }
        next += Ticks(1000) / fps;
        WaitUntil(next);
    }
    if (camera != nullptr) {
        const HRESULT stopped = DuetCameraStop(camera);
        std::wprintf(L"virtual camera stopped: 0x%08X\n", static_cast<unsigned>(stopped));
    }
    return result;
}

}

int wmain(int argc, wchar_t** argv)
{
    if (argc < 2) {
        std::wprintf(L"usage: DuetFeed window|link|camera|device|encode [--width W] [--height H] [--fps F] [--seconds S] [--malformed] [--focus] [--out file]\n");
        return 2;
    }
    std::setvbuf(stdout, nullptr, _IONBF, 0);
    ComScope com;
    MediaFoundationScope mediaFoundation;
    HRESULT result = com.Enter(COINIT_MULTITHREADED);
    if (SUCCEEDED(result)) {
        result = mediaFoundation.Enter();
    }
    const UINT32 seconds = Number(argc, argv, L"--seconds", 10);
    if (SUCCEEDED(result) && wcscmp(argv[1], L"encode") == 0) {
        result = WriteStream(Number(argc, argv, L"--width", 1280), Number(argc, argv, L"--height", 720), Number(argc, argv, L"--fps", 30), seconds,
            Option(argc, argv, L"--out", nullptr));
    } else if (SUCCEEDED(result) && wcscmp(argv[1], L"device") == 0) {
        result = HoldDevice(seconds);
    } else if (SUCCEEDED(result) && wcscmp(argv[1], L"window") == 0) {
        result = RunWindow(Number(argc, argv, L"--width", 1280), Number(argc, argv, L"--height", 720), Number(argc, argv, L"--fps", 60), seconds, Flag(argc, argv, L"--focus"));
    } else if (SUCCEEDED(result)) {
        result = RunCamera(wcscmp(argv[1], L"camera") == 0, Flag(argc, argv, L"--malformed"), Number(argc, argv, L"--fps", 30), seconds);
    }
    return Report(result);
}
