#include "H264Decoder.h"

#include <codecapi.h>
#include <wmcodecdsp.h>

#include <cstring>

using Microsoft::WRL::ComPtr;

namespace duet {

HRESULT H264Decoder::Initialize(IMFDXGIDeviceManager* deviceManager)
{
    RETURN_IF_FAILED(CoCreateInstance(CLSID_CMSH264DecoderMFT, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&transform_)));
    ComPtr<IMFAttributes> attributes;
    RETURN_IF_FAILED(transform_->GetAttributes(&attributes));
    RETURN_IF_FAILED(attributes->SetUINT32(MF_LOW_LATENCY, TRUE));
    if (deviceManager != nullptr) {
        RETURN_IF_FAILED(transform_->ProcessMessage(MFT_MESSAGE_SET_D3D_MANAGER, reinterpret_cast<ULONG_PTR>(deviceManager)));
    }
    ComPtr<IMFMediaType> input;
    RETURN_IF_FAILED(MFCreateMediaType(&input));
    RETURN_IF_FAILED(input->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video));
    RETURN_IF_FAILED(input->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_H264));
    RETURN_IF_FAILED(transform_->SetInputType(0, input.Get(), 0));
    RETURN_IF_FAILED(ConfigureOutput());
    RETURN_IF_FAILED(transform_->ProcessMessage(MFT_MESSAGE_NOTIFY_BEGIN_STREAMING, 0));
    return transform_->ProcessMessage(MFT_MESSAGE_NOTIFY_START_OF_STREAM, 0);
}

HRESULT H264Decoder::Decode(uint8_t flags, int64_t ptsMicroseconds, const uint8_t* data, uint32_t size, ComPtr<IMFSample>& frame)
{
    frame.Reset();
    if (flags & PacketCodecConfig) {
        if (size > 64 * 1024) {
            return HRESULT_FROM_WIN32(ERROR_INVALID_DATA);
        }
        codecConfig_.assign(data, data + size);
        return S_OK;
    }
    const bool keyFrame = (flags & PacketKeyFrame) != 0;
    if (waitingForKeyFrame_ && !keyFrame) {
        return S_FALSE;
    }
    const HRESULT result = Submit(keyFrame, ptsMicroseconds, data, size, frame);
    if (FAILED(result)) {
        waitingForKeyFrame_ = true;
        frame.Reset();
        const HRESULT flushed = transform_->ProcessMessage(MFT_MESSAGE_COMMAND_FLUSH, 0);
        return FAILED(flushed) ? flushed : result;
    }
    if (keyFrame) {
        waitingForKeyFrame_ = false;
    }
    return result;
}

HRESULT H264Decoder::Submit(bool keyFrame, int64_t ptsMicroseconds, const uint8_t* data, uint32_t size, ComPtr<IMFSample>& frame)
{
    const DWORD prefix = keyFrame ? static_cast<DWORD>(codecConfig_.size()) : 0;
    ComPtr<IMFMediaBuffer> buffer;
    RETURN_IF_FAILED(MFCreateMemoryBuffer(prefix + size, &buffer));
    {
        BufferLock lock(buffer.Get());
        RETURN_IF_FAILED(lock.Lock());
        if (prefix != 0) {
            std::memcpy(lock.Data(), codecConfig_.data(), prefix);
        }
        std::memcpy(lock.Data() + prefix, data, size);
    }
    RETURN_IF_FAILED(buffer->SetCurrentLength(prefix + size));

    ComPtr<IMFSample> sample;
    RETURN_IF_FAILED(MFCreateSample(&sample));
    RETURN_IF_FAILED(sample->AddBuffer(buffer.Get()));
    RETURN_IF_FAILED(sample->SetSampleTime(ptsMicroseconds * 10));
    if (keyFrame) {
        RETURN_IF_FAILED(sample->SetUINT32(MFSampleExtension_CleanPoint, TRUE));
    }
    HRESULT accepted = transform_->ProcessInput(0, sample.Get(), 0);
    if (accepted == MF_E_NOTACCEPTING) {
        RETURN_IF_FAILED(Drain(frame));
        accepted = transform_->ProcessInput(0, sample.Get(), 0);
    }
    RETURN_IF_FAILED(accepted);
    return Drain(frame);
}

HRESULT H264Decoder::Drain(ComPtr<IMFSample>& frame)
{
    for (;;) {
        const bool allocates = (outputInfo_.dwFlags & (MFT_OUTPUT_STREAM_PROVIDES_SAMPLES | MFT_OUTPUT_STREAM_CAN_PROVIDE_SAMPLES)) == 0;
        ComPtr<IMFSample> output;
        if (allocates) {
            ComPtr<IMFMediaBuffer> buffer;
            RETURN_IF_FAILED(MFCreateAlignedMemoryBuffer(outputInfo_.cbSize, outputInfo_.cbAlignment > 0 ? outputInfo_.cbAlignment - 1 : 0, &buffer));
            RETURN_IF_FAILED(MFCreateSample(&output));
            RETURN_IF_FAILED(output->AddBuffer(buffer.Get()));
        }
        MFT_OUTPUT_DATA_BUFFER result{0, output.Get(), 0, nullptr};
        DWORD status = 0;
        const HRESULT produced = transform_->ProcessOutput(0, 1, &result, &status);
        if (result.pEvents != nullptr) {
            result.pEvents->Release();
        }
        ComPtr<IMFSample> provided;
        if (!allocates) {
            provided.Attach(result.pSample);
        }
        if (produced == MF_E_TRANSFORM_NEED_MORE_INPUT) {
            return S_OK;
        }
        if (produced == MF_E_TRANSFORM_STREAM_CHANGE) {
            RETURN_IF_FAILED(ConfigureOutput());
            continue;
        }
        RETURN_IF_FAILED(produced);
        frame = allocates ? output : provided;
    }
}

HRESULT H264Decoder::ConfigureOutput()
{
    for (DWORD index = 0;; ++index) {
        ComPtr<IMFMediaType> type;
        RETURN_IF_FAILED(transform_->GetOutputAvailableType(0, index, &type));
        GUID subtype{};
        RETURN_IF_FAILED(type->GetGUID(MF_MT_SUBTYPE, &subtype));
        if (subtype != MFVideoFormat_NV12) {
            continue;
        }
        RETURN_IF_FAILED(transform_->SetOutputType(0, type.Get(), 0));
        UINT32 width = 0;
        UINT32 height = 0;
        RETURN_IF_FAILED(MFGetAttributeSize(type.Get(), MF_MT_FRAME_SIZE, &width, &height));
        MFVideoArea aperture{};
        const bool cropped = SUCCEEDED(type->GetBlob(MF_MT_MINIMUM_DISPLAY_APERTURE, reinterpret_cast<UINT8*>(&aperture), sizeof aperture, nullptr));
        LONG stride = static_cast<LONG>(MFGetAttributeUINT32(type.Get(), MF_MT_DEFAULT_STRIDE, 0));
        if (stride == 0) {
            RETURN_IF_FAILED(MFGetStrideForBitmapInfoHeader(MFVideoFormat_NV12.Data1, width, &stride));
        }
        geometry_ = {
            cropped ? static_cast<UINT32>(aperture.Area.cx) : width,
            cropped ? static_cast<UINT32>(aperture.Area.cy) : height,
            height,
            stride,
            MFGetAttributeUINT32(type.Get(), MF_MT_YUV_MATRIX, MFVideoTransferMatrix_BT709),
            MFGetAttributeUINT32(type.Get(), MF_MT_VIDEO_NOMINAL_RANGE, MFNominalRange_16_235) == MFNominalRange_0_255,
        };
        return transform_->GetOutputStreamInfo(0, &outputInfo_);
    }
}

}
