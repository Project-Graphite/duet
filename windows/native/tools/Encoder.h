#pragma once

#include "Tools.h"
#include "../shared/H264Encoder.h"

#include <random>

namespace duet::tools {

class Encoder {
public:
    HRESULT Initialize(UINT32 width, UINT32 height, UINT32 fps, UINT32 bitrate, bool noisy = false);
    HRESULT Encode(UINT32 index, std::vector<EncodedPacket>& packets);
    HRESULT ForceKeyFrame();

private:
    H264Encoder encoder_;
    UINT32 width_ = 0;
    UINT32 height_ = 0;
    UINT32 fps_ = 0;
    bool noisy_ = false;
    std::mt19937 noise_;
};

}
