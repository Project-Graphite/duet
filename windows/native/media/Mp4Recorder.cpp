#include "Mp4Recorder.h"

#include <algorithm>
#include <cstring>

using Microsoft::WRL::ComPtr;

namespace duet {

HRESULT Mp4Recorder::Open(const wchar_t* path, UINT32 width, UINT32 height, const std::vector<uint8_t>& codecConfig)
{
    path_ = path;
    codecConfig_ = codecConfig;
    ComPtr<IMFAttributes> attributes;
    RETURN_IF_FAILED(MFCreateAttributes(&attributes, 2));
    RETURN_IF_FAILED(attributes->SetGUID(MF_TRANSCODE_CONTAINERTYPE, MFTranscodeContainerType_MPEG4));
    RETURN_IF_FAILED(attributes->SetUINT32(MF_SINK_WRITER_DISABLE_THROTTLING, TRUE));
    RETURN_IF_FAILED(MFCreateSinkWriterFromURL(path, nullptr, attributes.Get(), &writer_));

    ComPtr<IMFMediaType> type;
    RETURN_IF_FAILED(MFCreateMediaType(&type));
    RETURN_IF_FAILED(type->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video));
    RETURN_IF_FAILED(type->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_H264));
    RETURN_IF_FAILED(MFSetAttributeSize(type.Get(), MF_MT_FRAME_SIZE, width, height));
    RETURN_IF_FAILED(MFSetAttributeRatio(type.Get(), MF_MT_FRAME_RATE, 60, 1));
    RETURN_IF_FAILED(MFSetAttributeRatio(type.Get(), MF_MT_PIXEL_ASPECT_RATIO, 1, 1));
    RETURN_IF_FAILED(type->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive));
    RETURN_IF_FAILED(type->SetUINT32(MF_MT_AVG_BITRATE, 8'000'000));
    RETURN_IF_FAILED(type->SetBlob(MF_MT_MPEG_SEQUENCE_HEADER, codecConfig_.data(), static_cast<UINT32>(codecConfig_.size())));
    DWORD stream = 0;
    RETURN_IF_FAILED(writer_->AddStream(type.Get(), &stream));
    RETURN_IF_FAILED(writer_->SetInputMediaType(stream, type.Get(), nullptr));
    return writer_->BeginWriting();
}

HRESULT Mp4Recorder::Write(bool keyFrame, int64_t ptsMicroseconds, const uint8_t* data, uint32_t size)
{
    if (!writer_) {
        return MF_E_INVALIDREQUEST;
    }
    if (!hasOrigin_) {
        origin_ = ptsMicroseconds;
        hasOrigin_ = true;
    }
    Frame next;
    next.keyFrame = keyFrame;
    next.time = (ptsMicroseconds - origin_) * 10;
    if (keyFrame) {
        next.data = codecConfig_;
    }
    next.data.insert(next.data.end(), data, data + size);
    if (hasPending_) {
        const LONGLONG duration = next.time - pending_.time;
        if (duration <= 0) {
            return S_FALSE;
        }
        RETURN_IF_FAILED(Emit(pending_, duration));
        lastDuration_ = (std::min)(duration, LONGLONG{10'000'000});
    }
    pending_ = std::move(next);
    hasPending_ = true;
    return S_OK;
}

HRESULT Mp4Recorder::Emit(const Frame& frame, LONGLONG duration)
{
    ComPtr<IMFMediaBuffer> buffer;
    RETURN_IF_FAILED(MFCreateMemoryBuffer(static_cast<DWORD>(frame.data.size()), &buffer));
    {
        BufferLock lock(buffer.Get());
        RETURN_IF_FAILED(lock.Lock());
        std::memcpy(lock.Data(), frame.data.data(), frame.data.size());
    }
    RETURN_IF_FAILED(buffer->SetCurrentLength(static_cast<DWORD>(frame.data.size())));
    ComPtr<IMFSample> sample;
    RETURN_IF_FAILED(MFCreateSample(&sample));
    RETURN_IF_FAILED(sample->AddBuffer(buffer.Get()));
    RETURN_IF_FAILED(sample->SetSampleTime(frame.time));
    RETURN_IF_FAILED(sample->SetSampleDuration(duration));
    if (frame.keyFrame) {
        RETURN_IF_FAILED(sample->SetUINT32(MFSampleExtension_CleanPoint, TRUE));
    }
    RETURN_IF_FAILED(writer_->WriteSample(0, sample.Get()));
    wroteAny_ = true;
    return S_OK;
}

HRESULT Mp4Recorder::Close()
{
    if (!writer_) {
        return S_OK;
    }
    const HRESULT last = hasPending_ ? Emit(pending_, lastDuration_) : S_OK;
    hasPending_ = false;
    if (!wroteAny_) {
        writer_.Reset();
        DeleteFileW(path_.c_str());
        return S_FALSE;
    }
    const HRESULT finalized = writer_->Finalize();
    writer_.Reset();
    return FAILED(last) ? last : finalized;
}

}
