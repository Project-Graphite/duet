#include "DuetConnection.h"

namespace duet {

#ifdef DUET_TEST_PIPE
constexpr const wchar_t* PipeName = CameraTestPipeName;
#else
constexpr const wchar_t* PipeName = CameraPipeName;
#endif

HRESULT DuetConnection::Open(UINT32 width, UINT32 height, UINT32 fps)
{
    Close();
    if (!readEvent_) {
        readEvent_.reset(CreateEventW(nullptr, TRUE, FALSE, nullptr));
        writeEvent_.reset(CreateEventW(nullptr, TRUE, FALSE, nullptr));
        if (!readEvent_ || !writeEvent_) {
            return LastError();
        }
        buffer_.resize(256 * 1024);
    }
    const HANDLE pipe = CreateFileW(PipeName, FILE_READ_DATA | FILE_WRITE_DATA | SYNCHRONIZE, 0, nullptr, OPEN_EXISTING,
        FILE_FLAG_OVERLAPPED | SECURITY_SQOS_PRESENT | SECURITY_IDENTIFICATION, nullptr);
    if (pipe == INVALID_HANDLE_VALUE) {
        return LastError();
    }
    pipe_.reset(pipe);
    uint8_t opened[CameraOpenedAtRateSize] = {CameraMessageOpenedAtRate};
    WriteBigEndian32(opened + 1, width);
    WriteBigEndian32(opened + 5, height);
    WriteBigEndian32(opened + 9, fps);
    HRESULT result = WritePipe(pipe_.get(), writeEvent_.get(), opened, sizeof opened, 200);
    if (SUCCEEDED(result)) {
        result = BeginRead();
    }
    if (FAILED(result)) {
        Close();
    }
    return result;
}

HRESULT DuetConnection::Receive(std::span<const uint8_t>& received)
{
    reading_ = false;
    DWORD size = 0;
    if (!GetOverlappedResult(pipe_.get(), &overlapped_, &size, FALSE)) {
        return LastError();
    }
    received = {buffer_.data(), size};
    return S_OK;
}

HRESULT DuetConnection::BeginRead()
{
    overlapped_ = {};
    overlapped_.hEvent = readEvent_.get();
    if (!ReadFile(pipe_.get(), buffer_.data(), static_cast<DWORD>(buffer_.size()), nullptr, &overlapped_) && GetLastError() != ERROR_IO_PENDING) {
        return LastError();
    }
    reading_ = true;
    return S_OK;
}

HRESULT DuetConnection::RequestKeyFrame()
{
    const uint8_t message = CameraMessageKeyFrame;
    return WritePipe(pipe_.get(), writeEvent_.get(), &message, sizeof message, 200);
}

void DuetConnection::Close() noexcept
{
    if (reading_) {
        CancelIoEx(pipe_.get(), &overlapped_);
        DWORD ignored = 0;
        GetOverlappedResult(pipe_.get(), &overlapped_, &ignored, TRUE);
        reading_ = false;
    }
    pipe_.reset();
}

}
