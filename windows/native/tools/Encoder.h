#pragma once

#include "Tools.h"

#include <mftransform.h>
#include <strmif.h>
#include <codecapi.h>

#include <random>
#include <vector>

namespace duet::tools {

struct EncodedPacket {
    uint8_t flags;
    int64_t pts;
    std::vector<uint8_t> data;
};

class Encoder {
public:
    HRESULT Initialize(UINT32 width, UINT32 height, UINT32 fps, UINT32 bitrate, bool noisy = false);
    HRESULT Encode(UINT32 index, std::vector<EncodedPacket>& packets);
    HRESULT ForceKeyFrame();

private:
    HRESULT Collect(std::vector<EncodedPacket>& packets);

    Microsoft::WRL::ComPtr<IMFTransform> transform_;
    Microsoft::WRL::ComPtr<ICodecAPI> codec_;
    MFT_OUTPUT_STREAM_INFO outputInfo_{};
    UINT32 width_ = 0;
    UINT32 height_ = 0;
    UINT32 fps_ = 0;
    bool configSent_ = false;
    bool noisy_ = false;
    std::mt19937 noise_;
};

}
