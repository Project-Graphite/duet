#pragma once

#include "..\shared\Common.h"
#include "..\shared\Placeholder.h"

#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <wrl/client.h>

#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <cwchar>
#include <string>

namespace duet::tools {

constexpr UINT32 PatternBits = 16;
constexpr BYTE BackgroundLuma = 150;
constexpr BYTE BackgroundU = 90;
constexpr BYTE BackgroundV = 200;
constexpr wchar_t CameraDeviceName[] = L"Duet (Windows Virtual Camera)";

enum class FrameKind { Placeholder, Pattern, Video, Unrecognised };

inline const wchar_t* Option(int argc, wchar_t** argv, const wchar_t* name, const wchar_t* fallback)
{
    for (int index = 2; index + 1 < argc; ++index) {
        if (wcscmp(argv[index], name) == 0) {
            return argv[index + 1];
        }
    }
    return fallback;
}

inline UINT32 Number(int argc, wchar_t** argv, const wchar_t* name, UINT32 fallback)
{
    const wchar_t* value = Option(argc, argv, name, nullptr);
    return value != nullptr ? static_cast<UINT32>(wcstoul(value, nullptr, 10)) : fallback;
}

inline bool Flag(int argc, wchar_t** argv, const wchar_t* name)
{
    for (int index = 2; index < argc; ++index) {
        if (wcscmp(argv[index], name) == 0) {
            return true;
        }
    }
    return false;
}

inline int Report(HRESULT result)
{
    if (FAILED(result)) {
        std::wprintf(L"failed: 0x%08X\n", static_cast<unsigned>(result));
        return 1;
    }
    return 0;
}

inline void DrawPattern(BYTE* frame, size_t pitch, UINT32 width, UINT32 height, UINT32 index)
{
    const UINT32 blockWidth = width / PatternBits;
    const UINT32 blockHeight = height / 8;
    const UINT32 bar = (index * 8) % (width - 16);
    for (UINT32 row = 0; row < height; ++row) {
        BYTE* line = frame + row * pitch;
        std::memset(line, BackgroundLuma, width);
        if (row < blockHeight) {
            for (UINT32 bit = 0; bit < PatternBits; ++bit) {
                std::memset(line + bit * blockWidth + blockWidth / 4, (index >> bit) & 1 ? 235 : 16, blockWidth / 2);
            }
        } else if (row >= height / 2) {
            std::memset(line + bar, 235, 16);
        }
    }
    BYTE* chroma = frame + pitch * height;
    for (UINT32 row = 0; row < height / 2; ++row) {
        for (UINT32 column = 0; column < width / 2; ++column) {
            chroma[row * pitch + column * 2] = BackgroundU;
            chroma[row * pitch + column * 2 + 1] = BackgroundV;
        }
    }
}

inline bool ReadPattern(const BYTE* frame, size_t pitch, UINT32 width, UINT32 height, UINT32& index)
{
    const auto luma = [&](UINT32 x, UINT32 y) {
        UINT32 sum = 0;
        for (UINT32 row = y - 4; row < y + 4; ++row) {
            for (UINT32 column = x - 4; column < x + 4; ++column) {
                sum += frame[row * pitch + column];
            }
        }
        return static_cast<int>(sum / 64);
    };
    const BYTE* chroma = frame + pitch * height;
    const size_t probe = (height * 3 / 16) * pitch + ((width / 2) & ~1u);
    const int u = chroma[probe];
    const int v = chroma[probe + 1];
    if (std::abs(luma(width / 2, height * 3 / 8) - BackgroundLuma) < 20 && std::abs(u - BackgroundU) < 20 && std::abs(v - BackgroundV) < 20) {
        const UINT32 blockWidth = width / PatternBits;
        index = 0;
        for (UINT32 bit = 0; bit < PatternBits; ++bit) {
            if (luma(bit * blockWidth + blockWidth / 2, height / 16) > 128) {
                index |= 1u << bit;
            }
        }
        return true;
    }
    return false;
}

inline FrameKind Classify(const BYTE* frame, size_t pitch, size_t length, UINT32 width, UINT32 height, UINT32& index)
{
    if (pitch < width || length < pitch * height * 3 / 2) {
        return FrameKind::Unrecognised;
    }
    if (MatchesPlaceholder(frame, pitch, width, height)) {
        return FrameKind::Placeholder;
    }
    return ReadPattern(frame, pitch, width, height, index) ? FrameKind::Pattern : FrameKind::Video;
}

inline HRESULT OpenInProcessCamera(const wchar_t* path, Microsoft::WRL::ComPtr<IMFMediaSource>& source)
{
    const HMODULE module = LoadLibraryW(path);
    if (module == nullptr) {
        return LastError();
    }
    const auto getClassObject = reinterpret_cast<HRESULT(STDAPICALLTYPE*)(REFCLSID, REFIID, void**)>(GetProcAddress(module, "DllGetClassObject"));
    if (getClassObject == nullptr) {
        return LastError();
    }
    Microsoft::WRL::ComPtr<IClassFactory> factory;
    RETURN_IF_FAILED(getClassObject(__uuidof(CameraActivator), IID_PPV_ARGS(&factory)));
    Microsoft::WRL::ComPtr<IMFActivate> activate;
    RETURN_IF_FAILED(factory->CreateInstance(nullptr, IID_PPV_ARGS(&activate)));
    return activate->ActivateObject(IID_PPV_ARGS(&source));
}

inline HRESULT ListCameras(IMFActivate*** devices, UINT32& count)
{
    Microsoft::WRL::ComPtr<IMFAttributes> attributes;
    RETURN_IF_FAILED(MFCreateAttributes(&attributes, 1));
    RETURN_IF_FAILED(attributes->SetGUID(MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE, MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_GUID));
    return MFEnumDeviceSources(attributes.Get(), devices, &count);
}

inline HRESULT OpenNamedCamera(const wchar_t* name, bool shared, Microsoft::WRL::ComPtr<IMFMediaSource>& source)
{
    IMFActivate** devices = nullptr;
    UINT32 count = 0;
    RETURN_IF_FAILED(ListCameras(&devices, count));
    HRESULT result = HRESULT_FROM_WIN32(ERROR_NOT_FOUND);
    for (UINT32 index = 0; index < count; ++index) {
        wchar_t* friendlyName = nullptr;
        UINT32 length = 0;
        if (result == HRESULT_FROM_WIN32(ERROR_NOT_FOUND) &&
            SUCCEEDED(devices[index]->GetAllocatedString(MF_DEVSOURCE_ATTRIBUTE_FRIENDLY_NAME, &friendlyName, &length))) {
            if (wcscmp(friendlyName, name) == 0) {
                result = devices[index]->SetUINT32(MF_DEVSOURCE_ATTRIBUTE_FRAMESERVER_SHARE_MODE, shared ? 1 : 0);
                if (SUCCEEDED(result)) {
                    result = devices[index]->ActivateObject(IID_PPV_ARGS(&source));
                }
            }
            CoTaskMemFree(friendlyName);
        }
        devices[index]->Release();
    }
    CoTaskMemFree(devices);
    return result;
}

inline HRESULT CreateCameraReader(IMFMediaSource* source, UINT32 width, UINT32 height, UINT32 fps, bool shared, Microsoft::WRL::ComPtr<IMFSourceReader>& reader)
{
    RETURN_IF_FAILED(MFCreateSourceReaderFromMediaSource(source, nullptr, &reader));
    if (shared) {
        Microsoft::WRL::ComPtr<IMFMediaType> current;
        RETURN_IF_FAILED(reader->GetCurrentMediaType(static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM), &current));
        UINT32 currentWidth = 0;
        UINT32 currentHeight = 0;
        RETURN_IF_FAILED(MFGetAttributeSize(current.Get(), MF_MT_FRAME_SIZE, &currentWidth, &currentHeight));
        return currentWidth == width && currentHeight == height ? S_OK : MF_E_INVALIDMEDIATYPE;
    }
    for (DWORD index = 0;; ++index) {
        Microsoft::WRL::ComPtr<IMFMediaType> type;
        RETURN_IF_FAILED(reader->GetNativeMediaType(static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM), index, &type));
        UINT32 typeWidth = 0;
        UINT32 typeHeight = 0;
        UINT32 numerator = 0;
        UINT32 denominator = 1;
        RETURN_IF_FAILED(MFGetAttributeSize(type.Get(), MF_MT_FRAME_SIZE, &typeWidth, &typeHeight));
        RETURN_IF_FAILED(MFGetAttributeRatio(type.Get(), MF_MT_FRAME_RATE, &numerator, &denominator));
        if (typeWidth == width && typeHeight == height && numerator == fps * denominator) {
            return reader->SetCurrentMediaType(static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM), nullptr, type.Get());
        }
    }
}

template <typename Inspect>
HRESULT InspectFrame(IMFSample* sample, UINT32 width, Inspect&& inspect)
{
    Microsoft::WRL::ComPtr<IMFMediaBuffer> buffer;
    RETURN_IF_FAILED(sample->GetBufferByIndex(0, &buffer));
    Microsoft::WRL::ComPtr<IMF2DBuffer2> surface;
    if (SUCCEEDED(buffer.As(&surface))) {
        BYTE* scanline = nullptr;
        LONG pitch = 0;
        BYTE* start = nullptr;
        DWORD length = 0;
        RETURN_IF_FAILED(surface->Lock2DSize(MF2DBuffer_LockFlags_Read, &scanline, &pitch, &start, &length));
        inspect(scanline, static_cast<size_t>(pitch), static_cast<size_t>(length - (scanline - start)));
        return surface->Unlock2D();
    }
    BufferLock lock(buffer.Get());
    RETURN_IF_FAILED(lock.Lock());
    inspect(lock.Data(), size_t{width}, size_t{lock.Length()});
    return S_OK;
}

}
