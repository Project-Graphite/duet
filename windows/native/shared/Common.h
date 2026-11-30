#pragma once

#include <windows.h>
#include <mfapi.h>
#include <mferror.h>

#include <cstdint>
#include <memory>

#define RETURN_IF_FAILED(expression)                 \
    do {                                             \
        const HRESULT returnIfFailed = (expression); \
        if (FAILED(returnIfFailed)) {                \
            return returnIfFailed;                   \
        }                                            \
    } while (false)

extern "C" __declspec(dllimport) LONG NTAPI RtlGetVersion(OSVERSIONINFOW* version);

#define DUET_CAMERA_CLSID "2CD28A56-4C7C-4ADD-BC0A-37B58DA451E5"

namespace duet {

class __declspec(uuid(DUET_CAMERA_CLSID)) CameraActivator;
inline constexpr wchar_t CameraSourceId[] = L"{" DUET_CAMERA_CLSID "}";
inline constexpr wchar_t CameraPipeName[] = L"\\\\.\\pipe\\ProjectGraphite.Duet.Camera";
inline constexpr wchar_t CameraTestPipeName[] = L"\\\\.\\pipe\\ProjectGraphite.Duet.Camera.Test";

inline constexpr uint8_t PacketCodecConfig = 1;
inline constexpr uint8_t PacketKeyFrame = 2;
inline constexpr uint32_t PacketHeaderSize = 13;
inline constexpr uint32_t MaxPacketPayload = 4 * 1024 * 1024;

inline constexpr uint8_t CameraMessageOpened = 1;
inline constexpr uint8_t CameraMessageKeyFrame = 2;
inline constexpr uint32_t CameraOpenedSize = 9;
inline constexpr uint8_t CameraMessageOpenedAtRate = 3;
inline constexpr uint32_t CameraOpenedAtRateSize = 13;

struct HandleCloser {
    void operator()(HANDLE handle) const noexcept
    {
        if (handle != nullptr && handle != INVALID_HANDLE_VALUE) {
            CloseHandle(handle);
        }
    }
};
using UniqueHandle = std::unique_ptr<void, HandleCloser>;

inline bool SupportsVirtualCamera() noexcept
{
    OSVERSIONINFOW version{sizeof version};
    return RtlGetVersion(&version) == 0 && version.dwBuildNumber >= 22000;
}

inline LONGLONG Now() noexcept
{
    LARGE_INTEGER counter;
    QueryPerformanceCounter(&counter);
    return counter.QuadPart;
}

inline int64_t NowMicroseconds() noexcept
{
    LARGE_INTEGER counter{};
    LARGE_INTEGER frequency{};
    QueryPerformanceCounter(&counter);
    QueryPerformanceFrequency(&frequency);
    return (counter.QuadPart / frequency.QuadPart) * 1'000'000 +
        (counter.QuadPart % frequency.QuadPart) * 1'000'000 / frequency.QuadPart;
}

inline double Milliseconds(LONGLONG ticks) noexcept
{
    LARGE_INTEGER frequency;
    QueryPerformanceFrequency(&frequency);
    return static_cast<double>(ticks) * 1000.0 / static_cast<double>(frequency.QuadPart);
}
inline HRESULT LastError() noexcept
{
    return HRESULT_FROM_WIN32(GetLastError());
}

class ComScope {
public:
    HRESULT Enter(DWORD model) noexcept
    {
        result_ = CoInitializeEx(nullptr, model);
        return result_;
    }
    ~ComScope()
    {
        if (SUCCEEDED(result_)) {
            CoUninitialize();
        }
    }

private:
    HRESULT result_ = E_FAIL;
};

class MediaFoundationScope {
public:
    HRESULT Enter() noexcept
    {
        result_ = MFStartup(MF_VERSION, MFSTARTUP_LITE);
        return result_;
    }
    ~MediaFoundationScope()
    {
        if (SUCCEEDED(result_)) {
            MFShutdown();
        }
    }

private:
    HRESULT result_ = E_FAIL;
};

class BufferLock {
public:
    explicit BufferLock(IMFMediaBuffer* buffer) noexcept : buffer_(buffer) {}
    BufferLock(const BufferLock&) = delete;
    BufferLock& operator=(const BufferLock&) = delete;
    ~BufferLock()
    {
        if (data_ != nullptr) {
            buffer_->Unlock();
        }
    }
    HRESULT Lock() noexcept { return buffer_->Lock(&data_, &capacity_, &length_); }
    BYTE* Data() const noexcept { return data_; }
    DWORD Length() const noexcept { return length_; }

private:
    IMFMediaBuffer* buffer_;
    BYTE* data_ = nullptr;
    DWORD capacity_ = 0;
    DWORD length_ = 0;
};

inline HRESULT WritePipe(HANDLE pipe, HANDLE event, const void* data, DWORD size, DWORD timeoutMilliseconds) noexcept
{
    OVERLAPPED overlapped{};
    overlapped.hEvent = event;
    if (!WriteFile(pipe, data, size, nullptr, &overlapped) && GetLastError() != ERROR_IO_PENDING) {
        return LastError();
    }
    DWORD written = 0;
    if (WaitForSingleObject(event, timeoutMilliseconds) != WAIT_OBJECT_0) {
        CancelIoEx(pipe, &overlapped);
        GetOverlappedResult(pipe, &overlapped, &written, TRUE);
        return HRESULT_FROM_WIN32(ERROR_TIMEOUT);
    }
    if (!GetOverlappedResult(pipe, &overlapped, &written, FALSE)) {
        return LastError();
    }
    return written == size ? S_OK : HRESULT_FROM_WIN32(ERROR_WRITE_FAULT);
}

inline uint32_t ReadBigEndian32(const uint8_t* bytes) noexcept
{
    return (uint32_t{bytes[0]} << 24) | (uint32_t{bytes[1]} << 16) | (uint32_t{bytes[2]} << 8) | bytes[3];
}

inline int64_t ReadBigEndian64(const uint8_t* bytes) noexcept
{
    return static_cast<int64_t>((uint64_t{ReadBigEndian32(bytes)} << 32) | ReadBigEndian32(bytes + 4));
}

inline void WriteBigEndian32(uint8_t* bytes, uint32_t value) noexcept
{
    bytes[0] = static_cast<uint8_t>(value >> 24);
    bytes[1] = static_cast<uint8_t>(value >> 16);
    bytes[2] = static_cast<uint8_t>(value >> 8);
    bytes[3] = static_cast<uint8_t>(value);
}

inline void WriteBigEndian64(uint8_t* bytes, int64_t value) noexcept
{
    WriteBigEndian32(bytes, static_cast<uint32_t>(static_cast<uint64_t>(value) >> 32));
    WriteBigEndian32(bytes + 4, static_cast<uint32_t>(value));
}

}
