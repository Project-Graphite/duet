#include "Encoder.h"

#include <wmcodecdsp.h>

using Microsoft::WRL::ComPtr;

namespace duet::tools {
namespace {

HRESULT SetCodecValue(ICodecAPI* codec, const GUID& property, VARTYPE type, ULONG value)
{
    VARIANT variant{};
    variant.vt = type;
    if (type == VT_BOOL) {
        variant.boolVal = value != 0 ? VARIANT_TRUE : VARIANT_FALSE;
    } else {
        variant.ulVal = value;
    }
    return codec->SetValue(&property, &variant);
}

HRESULT SetVideoType(IMFMediaType* type, const GUID& subtype, UINT32 width, UINT32 height, UINT32 fps)
{
    RETURN_IF_FAILED(type->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video));
    RETURN_IF_FAILED(type->SetGUID(MF_MT_SUBTYPE, subtype));
    RETURN_IF_FAILED(MFSetAttributeSize(type, MF_MT_FRAME_SIZE, width, height));
    RETURN_IF_FAILED(MFSetAttributeRatio(type, MF_MT_FRAME_RATE, fps, 1));
    RETURN_IF_FAILED(MFSetAttributeRatio(type, MF_MT_PIXEL_ASPECT_RATIO, 1, 1));
    return type->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive);
}

size_t FindStartCode(const BYTE* data, size_t size, size_t from)
{
    for (size_t position = from; position + 3 <= size; ++position) {
        if (data[position] == 0 && data[position + 1] == 0 && data[position + 2] == 1) {
            return position > from && data[position - 1] == 0 ? position - 1 : position;
        }
    }
    return size;
}

}

HRESULT Encoder::Initialize(UINT32 width, UINT32 height, UINT32 fps, UINT32 bitrate, bool noisy)
{
    noisy_ = noisy;
    width_ = width;
    height_ = height;
    fps_ = fps;
    configSent_ = false;
    RETURN_IF_FAILED(CoCreateInstance(CLSID_MSH264EncoderMFT, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&transform_)));
    RETURN_IF_FAILED(transform_.As(&codec_));
    RETURN_IF_FAILED(SetCodecValue(codec_.Get(), CODECAPI_AVLowLatencyMode, VT_BOOL, TRUE));
    RETURN_IF_FAILED(SetCodecValue(codec_.Get(), CODECAPI_AVEncCommonRateControlMode, VT_UI4, eAVEncCommonRateControlMode_CBR));
    RETURN_IF_FAILED(SetCodecValue(codec_.Get(), CODECAPI_AVEncMPVGOPSize, VT_UI4, fps));
    RETURN_IF_FAILED(SetCodecValue(codec_.Get(), CODECAPI_AVEncMPVDefaultBPictureCount, VT_UI4, 0));
    ComPtr<IMFMediaType> output;
    RETURN_IF_FAILED(MFCreateMediaType(&output));
    RETURN_IF_FAILED(SetVideoType(output.Get(), MFVideoFormat_H264, width, height, fps));
    RETURN_IF_FAILED(output->SetUINT32(MF_MT_AVG_BITRATE, bitrate));
    RETURN_IF_FAILED(output->SetUINT32(MF_MT_MPEG2_PROFILE, eAVEncH264VProfile_Base));
    RETURN_IF_FAILED(transform_->SetOutputType(0, output.Get(), 0));
    ComPtr<IMFMediaType> input;
    RETURN_IF_FAILED(MFCreateMediaType(&input));
    RETURN_IF_FAILED(SetVideoType(input.Get(), MFVideoFormat_NV12, width, height, fps));
    RETURN_IF_FAILED(transform_->SetInputType(0, input.Get(), 0));
    RETURN_IF_FAILED(transform_->GetOutputStreamInfo(0, &outputInfo_));
    RETURN_IF_FAILED(transform_->ProcessMessage(MFT_MESSAGE_NOTIFY_BEGIN_STREAMING, 0));
    return transform_->ProcessMessage(MFT_MESSAGE_NOTIFY_START_OF_STREAM, 0);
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
    ComPtr<IMFSample> sample;
    RETURN_IF_FAILED(MFCreateSample(&sample));
    RETURN_IF_FAILED(sample->AddBuffer(buffer.Get()));
    RETURN_IF_FAILED(sample->SetSampleTime(static_cast<LONGLONG>(index) * 10'000'000 / fps_));
    RETURN_IF_FAILED(sample->SetSampleDuration(10'000'000 / fps_));
    HRESULT accepted = transform_->ProcessInput(0, sample.Get(), 0);
    if (accepted == MF_E_NOTACCEPTING) {
        RETURN_IF_FAILED(Collect(packets));
        accepted = transform_->ProcessInput(0, sample.Get(), 0);
    }
    RETURN_IF_FAILED(accepted);
    return Collect(packets);
}

HRESULT Encoder::ForceKeyFrame()
{
    return SetCodecValue(codec_.Get(), CODECAPI_AVEncVideoForceKeyFrame, VT_UI4, 1);
}

HRESULT Encoder::Collect(std::vector<EncodedPacket>& packets)
{
    for (;;) {
        ComPtr<IMFMediaBuffer> buffer;
        RETURN_IF_FAILED(MFCreateMemoryBuffer(outputInfo_.cbSize, &buffer));
        ComPtr<IMFSample> output;
        RETURN_IF_FAILED(MFCreateSample(&output));
        RETURN_IF_FAILED(output->AddBuffer(buffer.Get()));
        MFT_OUTPUT_DATA_BUFFER result{0, output.Get(), 0, nullptr};
        DWORD status = 0;
        const HRESULT produced = transform_->ProcessOutput(0, 1, &result, &status);
        if (result.pEvents != nullptr) {
            result.pEvents->Release();
        }
        if (produced == MF_E_TRANSFORM_NEED_MORE_INPUT) {
            return S_OK;
        }
        RETURN_IF_FAILED(produced);
        LONGLONG time = 0;
        RETURN_IF_FAILED(output->GetSampleTime(&time));
        const bool keyFrame = MFGetAttributeUINT32(output.Get(), MFSampleExtension_CleanPoint, FALSE) != FALSE;
        BufferLock lock(buffer.Get());
        RETURN_IF_FAILED(lock.Lock());
        std::vector<uint8_t> config;
        std::vector<uint8_t> frame;
        for (size_t start = FindStartCode(lock.Data(), lock.Length(), 0); start < lock.Length();) {
            const size_t payload = start + (lock.Data()[start + 2] == 1 ? 3 : 4);
            const size_t next = FindStartCode(lock.Data(), lock.Length(), payload);
            const BYTE type = payload < lock.Length() ? lock.Data()[payload] & 0x1F : 0;
            auto& target = type == 7 || type == 8 ? config : frame;
            target.insert(target.end(), lock.Data() + start, lock.Data() + next);
            start = next;
        }
        if (!config.empty() && !configSent_) {
            packets.push_back({PacketCodecConfig, time / 10, std::move(config)});
            configSent_ = true;
        }
        packets.push_back({static_cast<uint8_t>(keyFrame ? PacketKeyFrame : 0), time / 10, std::move(frame)});
    }
}

}
