#pragma once

#include "Common.h"

#include <mfidl.h>
#include <mftransform.h>
#include <wrl/client.h>

#include <vector>

namespace duet {

class AacDecoder {
public:
    ~AacDecoder();

    HRESULT Initialize(UINT32 sampleRate, UINT32 channels, const uint8_t* config, uint32_t configSize);
    HRESULT Decode(const uint8_t* data, uint32_t size, int64_t ptsMicroseconds, std::vector<uint8_t>& pcm);

private:
    HRESULT Collect(std::vector<uint8_t>& pcm);
    HRESULT ConfigureOutput();
    void Reset();

    Microsoft::WRL::ComPtr<IMFTransform> transform_;
    MFT_OUTPUT_STREAM_INFO outputInfo_{};
    UINT32 channels_ = 0;
};

}
