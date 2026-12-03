#include "H264Encoder.h"

#include <wmcodecdsp.h>

#include <algorithm>
#include <utility>

using Microsoft::WRL::ComPtr;

namespace duet {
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

HRESULT ApplySettings(ICodecAPI* codec, UINT32 groupFrames)
{
    SetCodecValue(codec, CODECAPI_AVLowLatencyMode, VT_BOOL, TRUE);
    SetCodecValue(codec, CODECAPI_AVEncMPVDefaultBPictureCount, VT_UI4, 0);
    const HRESULT rate = SetCodecValue(codec, CODECAPI_AVEncCommonRateControlMode, VT_UI4, eAVEncCommonRateControlMode_CBR);
    const HRESULT group = SetCodecValue(codec, CODECAPI_AVEncMPVGOPSize, VT_UI4, groupFrames);
    return FAILED(rate) ? rate : group;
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

template<typename Consume>
bool EachNal(const BYTE* data, size_t size, size_t lengthBytes, Consume consume)
{
    if (size == 0) return false;
    const size_t first = FindStartCode(data, size, 0);
    if (first < size && std::all_of(data, data + first, [](BYTE value) { return value == 0; })) {
        for (size_t start = first; start < size;) {
            const size_t payload = start + (data[start + 2] == 1 ? 3 : 4);
            const size_t next = FindStartCode(data, size, payload);
            if (payload < next) consume(data + payload, next - payload);
            start = next;
        }
        return true;
    }

    for (size_t offset = 0; offset < size;) {
        if (size - offset < lengthBytes) return false;
        size_t length = 0;
        for (size_t i = 0; i < lengthBytes; ++i) length = length * 256 + data[offset++];
        if (length == 0 || length > size - offset) return false;
        consume(data + offset, length);
        offset += length;
    }
    return true;
}

void Append(std::vector<uint8_t>& target, const BYTE* nal, size_t size)
{
    target.insert(target.end(), {0, 0, 0, 1});
    target.insert(target.end(), nal, nal + size);
}

}

H264Encoder::~H264Encoder()
{
    Reset();
}

void H264Encoder::Reset()
{
    ComPtr<IMFShutdown> shutdown;
    if (transform_ && SUCCEEDED(transform_.As(&shutdown))) shutdown->Shutdown();
    events_.Reset();
    codec_.Reset();
    transform_.Reset();
    deviceManager_.Reset();
    inputId_ = 0;
    outputId_ = 0;
    inputRequests_ = 0;
    lengthBytes_ = 4;
    sps_.clear();
    pps_.clear();
    sentConfig_.clear();
}

HRESULT H264Encoder::Initialize(UINT32 width, UINT32 height, UINT32 fps, UINT32 bitrate, ID3D11Device* device, UINT32 groupSeconds)
{
    Reset();
    groupFrames_ = fps * groupSeconds;
    if (device != nullptr) {
        const MFT_REGISTER_TYPE_INFO input{MFMediaType_Video, MFVideoFormat_NV12};
        const MFT_REGISTER_TYPE_INFO output{MFMediaType_Video, MFVideoFormat_H264};
        IMFActivate** candidates = nullptr;
        UINT32 count = 0;
        if (SUCCEEDED(MFTEnumEx(MFT_CATEGORY_VIDEO_ENCODER, MFT_ENUM_FLAG_HARDWARE | MFT_ENUM_FLAG_SORTANDFILTER,
            &input, &output, &candidates, &count))) {
            bool configured = false;
            for (UINT32 i = 0; i < count; ++i) {
                if (!configured && SUCCEEDED(candidates[i]->ActivateObject(IID_PPV_ARGS(&transform_)))) {
                    configured = SUCCEEDED(Configure(width, height, fps, bitrate, device));
                    if (!configured) Reset();
                }
                candidates[i]->Release();
            }
            CoTaskMemFree(candidates);
            if (configured) return S_OK;
        }
    }

    RETURN_IF_FAILED(CoCreateInstance(CLSID_MSH264EncoderMFT, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&transform_)));
    return Configure(width, height, fps, bitrate, nullptr);
}

HRESULT H264Encoder::Configure(UINT32 width, UINT32 height, UINT32 fps, UINT32 bitrate, ID3D11Device* device)
{
    ComPtr<IMFAttributes> attributes;
    RETURN_IF_FAILED(transform_->GetAttributes(&attributes));
    if (MFGetAttributeUINT32(attributes.Get(), MF_TRANSFORM_ASYNC, FALSE)) {
        RETURN_IF_FAILED(attributes->SetUINT32(MF_TRANSFORM_ASYNC_UNLOCK, TRUE));
        RETURN_IF_FAILED(transform_.As(&events_));
    }
    if (device != nullptr && MFGetAttributeUINT32(attributes.Get(), MF_SA_D3D11_AWARE, FALSE)) {
        UINT token = 0;
        if (FAILED(MFCreateDXGIDeviceManager(&token, &deviceManager_)) ||
            FAILED(deviceManager_->ResetDevice(device, token)) ||
            FAILED(transform_->ProcessMessage(MFT_MESSAGE_SET_D3D_MANAGER, reinterpret_cast<ULONG_PTR>(deviceManager_.Get())))) {
            deviceManager_.Reset();
        }
    }

    const HRESULT streams = transform_->GetStreamIDs(1, &inputId_, 1, &outputId_);
    if (streams != E_NOTIMPL) RETURN_IF_FAILED(streams);
    RETURN_IF_FAILED(transform_.As(&codec_));
    ApplySettings(codec_.Get(), groupFrames_);

    ComPtr<IMFMediaType> output;
    RETURN_IF_FAILED(MFCreateMediaType(&output));
    RETURN_IF_FAILED(SetVideoType(output.Get(), MFVideoFormat_H264, width, height, fps));
    RETURN_IF_FAILED(output->SetUINT32(MF_MT_AVG_BITRATE, bitrate));
    RETURN_IF_FAILED(output->SetUINT32(MF_MT_MPEG2_PROFILE, eAVEncH264VProfile_Base));
    RETURN_IF_FAILED(transform_->SetOutputType(outputId_, output.Get(), 0));
    ComPtr<IMFMediaType> input;
    RETURN_IF_FAILED(MFCreateMediaType(&input));
    RETURN_IF_FAILED(SetVideoType(input.Get(), MFVideoFormat_NV12, width, height, fps));
    RETURN_IF_FAILED(input->SetUINT32(MF_MT_DEFAULT_STRIDE, width));
    RETURN_IF_FAILED(transform_->SetInputType(inputId_, input.Get(), 0));
    RETURN_IF_FAILED(ApplySettings(codec_.Get(), groupFrames_));
    RETURN_IF_FAILED(transform_->GetOutputStreamInfo(outputId_, &outputInfo_));
    duration_ = 10'000'000 / fps;
    ReadConfig();
    RETURN_IF_FAILED(transform_->ProcessMessage(MFT_MESSAGE_NOTIFY_BEGIN_STREAMING, 0));
    return transform_->ProcessMessage(MFT_MESSAGE_NOTIFY_START_OF_STREAM, 0);
}

HRESULT H264Encoder::Poll(std::vector<EncodedPacket>& packets)
{
    if (!events_) return S_OK;
    for (;;) {
        ComPtr<IMFMediaEvent> event;
        const HRESULT received = events_->GetEvent(MF_EVENT_FLAG_NO_WAIT, &event);
        if (received == MF_E_NO_EVENTS_AVAILABLE) return S_OK;
        RETURN_IF_FAILED(received);
        HRESULT status = S_OK;
        RETURN_IF_FAILED(event->GetStatus(&status));
        RETURN_IF_FAILED(status);
        MediaEventType type = MEUnknown;
        RETURN_IF_FAILED(event->GetType(&type));
        if (type == METransformNeedInput) ++inputRequests_;
        if (type == METransformHaveOutput) RETURN_IF_FAILED(Collect(packets));
    }
}

HRESULT H264Encoder::Encode(IMFMediaBuffer* buffer, LONGLONG time, std::vector<EncodedPacket>& packets)
{
    ComPtr<IMFSample> sample;
    RETURN_IF_FAILED(MFCreateSample(&sample));
    RETURN_IF_FAILED(sample->AddBuffer(buffer));
    RETURN_IF_FAILED(sample->SetSampleTime(time));
    RETURN_IF_FAILED(sample->SetSampleDuration(duration_));
    HRESULT accepted = transform_->ProcessInput(inputId_, sample.Get(), 0);
    if (!events_ && accepted == MF_E_NOTACCEPTING) {
        RETURN_IF_FAILED(Collect(packets));
        accepted = transform_->ProcessInput(inputId_, sample.Get(), 0);
    }
    RETURN_IF_FAILED(accepted);
    if (!events_) return Collect(packets);
    --inputRequests_;
    return Poll(packets);
}

HRESULT H264Encoder::ForceKeyFrame()
{
    return SetCodecValue(codec_.Get(), CODECAPI_AVEncVideoForceKeyFrame, VT_UI4, 1);
}

HRESULT H264Encoder::Collect(std::vector<EncodedPacket>& packets)
{
    for (;;) {
        ComPtr<IMFSample> allocated;
        if ((outputInfo_.dwFlags & (MFT_OUTPUT_STREAM_PROVIDES_SAMPLES | MFT_OUTPUT_STREAM_CAN_PROVIDE_SAMPLES)) == 0) {
            ComPtr<IMFMediaBuffer> buffer;
            const DWORD alignment = outputInfo_.cbAlignment;
            RETURN_IF_FAILED(MFCreateAlignedMemoryBuffer(outputInfo_.cbSize, alignment == 0 ? 0 : alignment - 1, &buffer));
            RETURN_IF_FAILED(MFCreateSample(&allocated));
            RETURN_IF_FAILED(allocated->AddBuffer(buffer.Get()));
        }

        MFT_OUTPUT_DATA_BUFFER result{outputId_, allocated.Get(), 0, nullptr};
        DWORD status = 0;
        const HRESULT produced = transform_->ProcessOutput(0, 1, &result, &status);
        ComPtr<IMFCollection> outputEvents;
        outputEvents.Attach(result.pEvents);
        ComPtr<IMFSample> sample;
        if (result.pSample == allocated.Get()) sample = allocated;
        else sample.Attach(result.pSample);
        if (produced == MF_E_TRANSFORM_NEED_MORE_INPUT) return S_OK;
        if (produced == MF_E_TRANSFORM_STREAM_CHANGE) {
            ComPtr<IMFMediaType> type;
            RETURN_IF_FAILED(transform_->GetOutputAvailableType(outputId_, 0, &type));
            RETURN_IF_FAILED(transform_->SetOutputType(outputId_, type.Get(), 0));
            RETURN_IF_FAILED(transform_->GetOutputStreamInfo(outputId_, &outputInfo_));
            ReadConfig();
        } else {
            RETURN_IF_FAILED(produced);
            if (sample) RETURN_IF_FAILED(Packetize(sample.Get(), packets));
        }
        if (events_) return S_OK;
    }
}

void H264Encoder::ReadConfig()
{
    ComPtr<IMFMediaType> type;
    UINT32 size = 0;
    if (FAILED(transform_->GetOutputCurrentType(outputId_, &type)) ||
        FAILED(type->GetBlobSize(MF_MT_MPEG_SEQUENCE_HEADER, &size)) || size < 4 || size >= MaxPacketPayload) return;
    std::vector<BYTE> blob(size);
    if (FAILED(type->GetBlob(MF_MT_MPEG_SEQUENCE_HEADER, blob.data(), size, nullptr))) return;
    const auto save = [this](const BYTE* data, size_t length) {
        const BYTE kind = data[0] & 0x1F;
        if (kind != 7 && kind != 8) return;
        auto& config = kind == 7 ? sps_ : pps_;
        config.clear();
        Append(config, data, length);
    };
    if (blob[0] == 1 && size >= 7) {
        lengthBytes_ = (blob[4] & 3u) + 1;
        size_t offset = 6;
        UINT count = blob[5] & 31u;
        for (UINT group = 0; group < 2; ++group) {
            for (UINT i = 0; i < count; ++i) {
                if (offset + 2 > blob.size()) return;
                const size_t length = (size_t{blob[offset]} << 8) | blob[offset + 1];
                offset += 2;
                if (length == 0 || length > blob.size() - offset) return;
                save(blob.data() + offset, length);
                offset += length;
            }
            if (offset >= blob.size()) return;
            count = blob[offset++];
        }
    } else {
        EachNal(blob.data(), blob.size(), lengthBytes_, save);
    }
}

HRESULT H264Encoder::Packetize(IMFSample* sample, std::vector<EncodedPacket>& packets)
{
    ComPtr<IMFMediaBuffer> buffer;
    RETURN_IF_FAILED(sample->ConvertToContiguousBuffer(&buffer));
    BufferLock lock(buffer.Get());
    RETURN_IF_FAILED(lock.Lock());
    if (lock.Length() > MaxPacketPayload) return MF_E_BUFFERTOOSMALL;
    bool idr = false;
    bool picture = false;
    std::vector<uint8_t> frame;
    if (!EachNal(lock.Data(), lock.Length(), lengthBytes_, [&](const BYTE* data, size_t size) {
        const BYTE kind = data[0] & 0x1F;
        if (kind == 7 || kind == 8) {
            auto& config = kind == 7 ? sps_ : pps_;
            config.clear();
            Append(config, data, size);
        } else {
            idr |= kind == 5;
            picture |= kind >= 1 && kind <= 5;
            Append(frame, data, size);
        }
    })) return MF_E_INVALID_STREAM_DATA;
    if (!picture) return S_OK;
    LONGLONG time = 0;
    RETURN_IF_FAILED(sample->GetSampleTime(&time));
    if (idr && !sps_.empty() && !pps_.empty()) {
        auto config = sps_;
        config.insert(config.end(), pps_.begin(), pps_.end());
        if (config != sentConfig_) {
            sentConfig_ = config;
            packets.push_back({PacketCodecConfig, time / 10, std::move(config)});
        }
    }
    packets.push_back({static_cast<uint8_t>(idr ? PacketKeyFrame : 0), time / 10, std::move(frame)});
    return S_OK;
}

}
