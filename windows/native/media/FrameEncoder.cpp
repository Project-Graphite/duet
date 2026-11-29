#include "Support.h"
#include "../shared/H264Encoder.h"

#include <mfidl.h>
#include <wrl/client.h>

using Microsoft::WRL::ComPtr;

struct DuetEncoder {
    duet::ComScope com;
    duet::MediaFoundationScope media;
    duet::H264Encoder encoder;
    UINT32 width = 0;
    UINT32 height = 0;
    bool keyFrame = true;
};

int32_t DuetEncoderOpen(int32_t width, int32_t height, int32_t fps, int32_t bitrate, DuetEncoder** encoder)
{
    if (encoder == nullptr || width <= 0 || height <= 0 || fps <= 0 || bitrate <= 0) return E_INVALIDARG;
    *encoder = nullptr;
    return duet::Guard([&]() -> HRESULT {
        auto created = std::make_unique<DuetEncoder>();
        RETURN_IF_FAILED(created->com.Enter(COINIT_MULTITHREADED));
        RETURN_IF_FAILED(created->media.Enter());
        created->width = static_cast<UINT32>(width);
        created->height = static_cast<UINT32>(height);
        RETURN_IF_FAILED(created->encoder.Initialize(created->width, created->height, static_cast<UINT32>(fps), static_cast<UINT32>(bitrate)));
        *encoder = created.release();
        return S_OK;
    });
}

int32_t DuetEncoderEncode(DuetEncoder* encoder, const uint8_t* nv12, int32_t size, int64_t ptsMicroseconds, DuetDesktopPacketCallback packet)
{
    if (encoder == nullptr || nv12 == nullptr || packet == nullptr) return E_INVALIDARG;
    const DWORD expected = encoder->width * encoder->height * 3 / 2;
    if (size != static_cast<int32_t>(expected)) return E_INVALIDARG;
    return duet::Guard([&]() -> HRESULT {
        std::vector<duet::EncodedPacket> packets;
        RETURN_IF_FAILED(encoder->encoder.Poll(packets));
        if (encoder->encoder.CanAccept()) {
            ComPtr<IMFMediaBuffer> buffer;
            RETURN_IF_FAILED(MFCreateMemoryBuffer(expected, &buffer));
            {
                duet::BufferLock lock(buffer.Get());
                RETURN_IF_FAILED(lock.Lock());
                memcpy(lock.Data(), nv12, expected);
            }
            RETURN_IF_FAILED(buffer->SetCurrentLength(expected));
            if (encoder->keyFrame) {
                RETURN_IF_FAILED(encoder->encoder.ForceKeyFrame());
                encoder->keyFrame = false;
            }
            RETURN_IF_FAILED(encoder->encoder.Encode(buffer.Get(), ptsMicroseconds * 10, packets));
        }
        for (const auto& encoded : packets) {
            if (packet(encoded.flags, encoded.pts, encoded.data.data(), static_cast<int32_t>(encoded.data.size())) != 0) encoder->keyFrame = true;
        }
        return S_OK;
    });
}

void DuetEncoderKeyFrame(DuetEncoder* encoder)
{
    if (encoder != nullptr) encoder->keyFrame = true;
}

void DuetEncoderClose(DuetEncoder* encoder)
{
    delete encoder;
}
