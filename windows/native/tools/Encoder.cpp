#include "Encoder.h"

using Microsoft::WRL::ComPtr;

namespace duet::tools {

HRESULT Encoder::Initialize(UINT32 width, UINT32 height, UINT32 fps, UINT32 bitrate, bool noisy)
{
    noisy_ = noisy;
    width_ = width;
    height_ = height;
    fps_ = fps;
    return encoder_.Initialize(width, height, fps, bitrate);
}

HRESULT Encoder::Encode(UINT32 index, std::vector<EncodedPacket>& packets)
{
    const DWORD size = width_ * height_ * 3 / 2;
    ComPtr<IMFMediaBuffer> buffer;
    RETURN_IF_FAILED(MFCreateMemoryBuffer(size, &buffer));
    {
        BufferLock lock(buffer.Get());
        RETURN_IF_FAILED(lock.Lock());
        DrawPattern(lock.Data(), width_, width_, height_, index);
        for (size_t offset = size_t{width_} * (height_ / 2); noisy_ && offset < size_t{width_} * height_; ++offset) {
            lock.Data()[offset] = static_cast<BYTE>(16 + noise_() % 220);
        }
    }
    RETURN_IF_FAILED(buffer->SetCurrentLength(size));
    return encoder_.Encode(buffer.Get(), static_cast<LONGLONG>(index) * 10'000'000 / fps_, packets);
}

HRESULT Encoder::ForceKeyFrame()
{
    return encoder_.ForceKeyFrame();
}

}
