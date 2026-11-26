#pragma once

#include "Common.h"

#include <mfapi.h>
#include <mfidl.h>
#include <mftransform.h>
#include <wrl/client.h>

#include <vector>

namespace duet {

struct VideoGeometry {
    UINT32 width = 0;
    UINT32 height = 0;
    UINT32 codedHeight = 0;
    LONG stride = 0;
    UINT32 matrix = MFVideoTransferMatrix_BT709;
    bool fullRange = false;
};

class H264Decoder {
public:
    HRESULT Initialize(IMFDXGIDeviceManager* deviceManager);
    HRESULT Decode(uint8_t flags, int64_t ptsMicroseconds, const uint8_t* data, uint32_t size, Microsoft::WRL::ComPtr<IMFSample>& frame);
    bool WaitingForKeyFrame() const noexcept { return waitingForKeyFrame_; }
    const VideoGeometry& Geometry() const noexcept { return geometry_; }

private:
    HRESULT Submit(bool keyFrame, int64_t ptsMicroseconds, const uint8_t* data, uint32_t size, Microsoft::WRL::ComPtr<IMFSample>& frame);
    HRESULT Drain(Microsoft::WRL::ComPtr<IMFSample>& frame);
    HRESULT ConfigureOutput();

    Microsoft::WRL::ComPtr<IMFTransform> transform_;
    MFT_OUTPUT_STREAM_INFO outputInfo_{};
    VideoGeometry geometry_;
    std::vector<uint8_t> codecConfig_;
    bool waitingForKeyFrame_ = true;
};

}
