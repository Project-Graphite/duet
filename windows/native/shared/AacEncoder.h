#pragma once

#include "Common.h"

#include <mfidl.h>
#include <mftransform.h>
#include <wrl/client.h>

#include <vector>

namespace duet {

struct AacPacket {
    uint8_t flags;
    int64_t pts;
    std::vector<uint8_t> data;
};

class AacEncoder {
public:
    ~AacEncoder();

    HRESULT Initialize(UINT32 sampleRate, UINT32 channels, UINT32 bitrate);
    HRESULT Encode(const uint8_t* pcm, uint32_t size, int64_t ptsMicroseconds, std::vector<AacPacket>& packets);

private:
    HRESULT Collect(std::vector<AacPacket>& packets);
    HRESULT ReadConfig();
    void Reset();

    Microsoft::WRL::ComPtr<IMFTransform> transform_;
    MFT_OUTPUT_STREAM_INFO outputInfo_{};
    DWORD inputId_ = 0;
    DWORD outputId_ = 0;
    UINT32 sampleRate_ = 0;
    UINT32 frameBytes_ = 0;
    std::vector<uint8_t> config_;
    std::vector<uint8_t> sentConfig_;
};

}
