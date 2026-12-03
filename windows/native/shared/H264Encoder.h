#pragma once

#include "Common.h"

#include <d3d11.h>
#include <mfidl.h>
#include <mftransform.h>
#include <strmif.h>
#include <codecapi.h>
#include <wrl/client.h>

#include <vector>

namespace duet {

struct EncodedPacket {
    uint8_t flags;
    int64_t pts;
    std::vector<uint8_t> data;
};

class H264Encoder {
public:
    ~H264Encoder();

    HRESULT Initialize(UINT32 width, UINT32 height, UINT32 fps, UINT32 bitrate, ID3D11Device* device = nullptr, UINT32 groupSeconds = 1);
    HRESULT Poll(std::vector<EncodedPacket>& packets);
    bool CanAccept() const { return !events_ || inputRequests_ != 0; }
    bool UsesTextures() const { return deviceManager_ != nullptr; }
    HRESULT Encode(IMFMediaBuffer* buffer, LONGLONG time, std::vector<EncodedPacket>& packets);
    HRESULT ForceKeyFrame();

private:
    HRESULT Configure(UINT32 width, UINT32 height, UINT32 fps, UINT32 bitrate, ID3D11Device* device);
    HRESULT Collect(std::vector<EncodedPacket>& packets);
    HRESULT Packetize(IMFSample* sample, std::vector<EncodedPacket>& packets);
    void ReadConfig();
    void Reset();

    Microsoft::WRL::ComPtr<IMFTransform> transform_;
    Microsoft::WRL::ComPtr<ICodecAPI> codec_;
    Microsoft::WRL::ComPtr<IMFMediaEventGenerator> events_;
    Microsoft::WRL::ComPtr<IMFDXGIDeviceManager> deviceManager_;
    MFT_OUTPUT_STREAM_INFO outputInfo_{};
    DWORD inputId_ = 0;
    DWORD outputId_ = 0;
    UINT32 inputRequests_ = 0;
    UINT32 groupFrames_ = 0;
    LONGLONG duration_ = 0;
    size_t lengthBytes_ = 4;
    std::vector<uint8_t> sps_;
    std::vector<uint8_t> pps_;
    std::vector<uint8_t> sentConfig_;
};

}
