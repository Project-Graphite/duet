#pragma once

#include "..\shared\Common.h"

#include <mfidl.h>
#include <mfreadwrite.h>
#include <wrl/client.h>

#include <string>
#include <vector>

namespace duet {

class Mp4Recorder {
public:
    HRESULT Open(const wchar_t* path, UINT32 width, UINT32 height, const std::vector<uint8_t>& codecConfig);
    HRESULT Write(bool keyFrame, int64_t ptsMicroseconds, const uint8_t* data, uint32_t size);
    HRESULT Close();
    const std::vector<uint8_t>& CodecConfig() const noexcept { return codecConfig_; }

private:
    struct Frame {
        bool keyFrame = false;
        LONGLONG time = 0;
        std::vector<uint8_t> data;
    };

    HRESULT Emit(const Frame& frame, LONGLONG duration);

    Microsoft::WRL::ComPtr<IMFSinkWriter> writer_;
    std::wstring path_;
    std::vector<uint8_t> codecConfig_;
    Frame pending_;
    bool hasPending_ = false;
    bool wroteAny_ = false;
    bool hasOrigin_ = false;
    int64_t origin_ = 0;
    LONGLONG lastDuration_ = 333333;
};

}
