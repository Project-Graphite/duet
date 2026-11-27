#pragma once

#include "..\shared\Common.h"

#include <span>
#include <vector>

namespace duet {

class DuetConnection {
public:
    DuetConnection() = default;
    DuetConnection(const DuetConnection&) = delete;
    DuetConnection& operator=(const DuetConnection&) = delete;
    ~DuetConnection() { Close(); }

    HRESULT Open(UINT32 width, UINT32 height, UINT32 fps);
    bool IsOpen() const noexcept { return pipe_ != nullptr; }
    HANDLE ReadEvent() const noexcept { return readEvent_.get(); }
    HRESULT Receive(std::span<const uint8_t>& received);
    HRESULT BeginRead();
    HRESULT RequestKeyFrame();
    void Close() noexcept;

private:
    UniqueHandle pipe_;
    UniqueHandle readEvent_;
    UniqueHandle writeEvent_;
    OVERLAPPED overlapped_{};
    std::vector<uint8_t> buffer_;
    bool reading_ = false;
};

}
