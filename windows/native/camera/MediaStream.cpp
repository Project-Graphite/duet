#include "MediaStream.h"

#include "DuetConnection.h"
#include "PacketParser.h"
#include "..\shared\H264Decoder.h"
#include "..\shared\Placeholder.h"

#include <ks.h>
#include <ksmedia.h>

#include <algorithm>
#include <cstring>
#include <new>
#include <utility>

using Microsoft::WRL::ComPtr;

namespace duet {
namespace {

constexpr LONGLONG StreamTimeout = 10'000'000;
constexpr LONGLONG RetryInterval = 5'000'000;
constexpr LONGLONG KeyFrameRequestInterval = 10'000'000;

HRESULT CreateVideoType(UINT32 width, UINT32 height, UINT32 fps, ComPtr<IMFMediaType>& type)
{
    RETURN_IF_FAILED(MFCreateMediaType(&type));
    RETURN_IF_FAILED(type->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video));
    RETURN_IF_FAILED(type->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_NV12));
    RETURN_IF_FAILED(MFSetAttributeSize(type.Get(), MF_MT_FRAME_SIZE, width, height));
    RETURN_IF_FAILED(MFSetAttributeRatio(type.Get(), MF_MT_FRAME_RATE, fps, 1));
    RETURN_IF_FAILED(MFSetAttributeRatio(type.Get(), MF_MT_PIXEL_ASPECT_RATIO, 1, 1));
    RETURN_IF_FAILED(type->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive));
    RETURN_IF_FAILED(type->SetUINT32(MF_MT_ALL_SAMPLES_INDEPENDENT, TRUE));
    RETURN_IF_FAILED(type->SetUINT32(MF_MT_FIXED_SIZE_SAMPLES, TRUE));
    RETURN_IF_FAILED(type->SetUINT32(MF_MT_DEFAULT_STRIDE, width));
    return type->SetUINT32(MF_MT_SAMPLE_SIZE, width * height * 3 / 2);
}

template <typename Fill>
HRESULT CreateFrame(IMFVideoSampleAllocatorEx* allocator, UINT32 width, UINT32 height, Fill&& fill, ComPtr<IMFSample>& frame)
{
    ComPtr<IMFMediaBuffer> buffer;
    if (allocator != nullptr) {
        const HRESULT allocated = allocator->AllocateSample(&frame);
        if (allocated == MF_E_SAMPLEALLOCATOR_EMPTY) {
            return S_FALSE;
        }
        RETURN_IF_FAILED(allocated);
        RETURN_IF_FAILED(frame->GetBufferByIndex(0, &buffer));
    } else {
        RETURN_IF_FAILED(MFCreate2DMediaBuffer(width, height, MFVideoFormat_NV12.Data1, FALSE, &buffer));
    }
    ComPtr<IMF2DBuffer2> surface;
    RETURN_IF_FAILED(buffer.As(&surface));
    BYTE* scanline = nullptr;
    LONG pitch = 0;
    BYTE* start = nullptr;
    DWORD length = 0;
    RETURN_IF_FAILED(surface->Lock2DSize(MF2DBuffer_LockFlags_Write, &scanline, &pitch, &start, &length));
    fill(scanline, static_cast<size_t>(pitch));
    RETURN_IF_FAILED(surface->Unlock2D());
    if (allocator != nullptr) {
        return S_OK;
    }
    RETURN_IF_FAILED(MFCreateSample(&frame));
    return frame->AddBuffer(buffer.Get());
}

HRESULT CreatePlaceholder(IMFVideoSampleAllocatorEx* allocator, UINT32 width, UINT32 height, ComPtr<IMFSample>& frame)
{
    return CreateFrame(allocator, width, height, [&](BYTE* target, size_t pitch) { DrawPlaceholder(target, pitch, width, height); }, frame);
}

HRESULT CopyDecoded(IMFVideoSampleAllocatorEx* allocator, IMFSample* decoded, const VideoGeometry& geometry, UINT32 width, UINT32 height, ComPtr<IMFSample>& frame)
{
    if (geometry.width != width || geometry.height != height || geometry.codedHeight < height || geometry.stride < static_cast<LONG>(width)) {
        return S_FALSE;
    }
    ComPtr<IMFMediaBuffer> buffer;
    RETURN_IF_FAILED(decoded->ConvertToContiguousBuffer(&buffer));
    BufferLock lock(buffer.Get());
    RETURN_IF_FAILED(lock.Lock());
    const size_t stride = static_cast<size_t>(geometry.stride);
    const size_t chroma = stride * geometry.codedHeight;
    if (lock.Length() < chroma + stride * (height / 2)) {
        return HRESULT_FROM_WIN32(ERROR_INVALID_DATA);
    }
    return CreateFrame(allocator, width, height, [&](BYTE* target, size_t pitch) {
        for (UINT32 row = 0; row < height; ++row) {
            std::memcpy(target + row * pitch, lock.Data() + row * stride, width);
        }
        for (UINT32 row = 0; row < height / 2; ++row) {
            std::memcpy(target + pitch * height + row * pitch, lock.Data() + chroma + row * stride, width);
        }
    }, frame);
}

HRESULT CopyFrame(IMFVideoSampleAllocatorEx* allocator, IMFSample* source, UINT32 width, UINT32 height, ComPtr<IMFSample>& frame)
{
    ComPtr<IMFMediaBuffer> buffer;
    RETURN_IF_FAILED(source->GetBufferByIndex(0, &buffer));
    ComPtr<IMF2DBuffer2> surface;
    RETURN_IF_FAILED(buffer.As(&surface));
    BYTE* scanline = nullptr;
    LONG pitch = 0;
    BYTE* start = nullptr;
    DWORD length = 0;
    RETURN_IF_FAILED(surface->Lock2DSize(MF2DBuffer_LockFlags_Read, &scanline, &pitch, &start, &length));
    const HRESULT copied = CreateFrame(allocator, width, height, [&](BYTE* target, size_t targetPitch) {
        for (UINT32 row = 0; row < height * 3 / 2; ++row) {
            std::memcpy(target + row * targetPitch, scanline + row * static_cast<size_t>(pitch), width);
        }
    }, frame);
    const HRESULT unlocked = surface->Unlock2D();
    return FAILED(copied) ? copied : unlocked;
}

}

HRESULT MediaStream::RuntimeClassInitialize(IMFMediaSource* source)
{
    source_ = source;
    RETURN_IF_FAILED(MFCreateEventQueue(&queue_));
    ComPtr<IMFMediaType> created[4];
    IMFMediaType* types[ARRAYSIZE(created)] = {};
    for (size_t index = 0; index < ARRAYSIZE(created); ++index) {
        RETURN_IF_FAILED(CreateVideoType(index % 2 == 0 ? 1920 : 1280, index % 2 == 0 ? 1080 : 720, index < 2 ? 30 : 60, created[index]));
        types[index] = created[index].Get();
    }
    RETURN_IF_FAILED(MFCreateStreamDescriptor(0, ARRAYSIZE(types), types, &descriptor_));
    ComPtr<IMFMediaTypeHandler> handler;
    RETURN_IF_FAILED(descriptor_->GetMediaTypeHandler(&handler));
    RETURN_IF_FAILED(handler->SetCurrentMediaType(types[0]));
    RETURN_IF_FAILED(descriptor_->SetGUID(MF_DEVICESTREAM_STREAM_CATEGORY, PINNAME_VIDEO_CAPTURE));
    RETURN_IF_FAILED(descriptor_->SetUINT32(MF_DEVICESTREAM_STREAM_ID, 0));
    RETURN_IF_FAILED(descriptor_->SetUINT32(MF_DEVICESTREAM_FRAMESERVER_SHARED, 1));
    RETURN_IF_FAILED(descriptor_->SetUINT32(MF_DEVICESTREAM_ATTRIBUTE_FRAMESOURCE_TYPES, MFFrameSourceTypes_Color));
    stopEvent_.reset(CreateEventW(nullptr, TRUE, FALSE, nullptr));
    return stopEvent_ ? S_OK : LastError();
}

HRESULT MediaStream::Start(IMFMediaType* type)
{
    UINT32 width = 0;
    UINT32 height = 0;
    UINT32 numerator = 0;
    UINT32 denominator = 0;
    RETURN_IF_FAILED(MFGetAttributeSize(type, MF_MT_FRAME_SIZE, &width, &height));
    RETURN_IF_FAILED(MFGetAttributeRatio(type, MF_MT_FRAME_RATE, &numerator, &denominator));
    if ((!(width == 1920 && height == 1080) && !(width == 1280 && height == 720)) || denominator != 1 || (numerator != 30 && numerator != 60)) {
        return MF_E_INVALIDMEDIATYPE;
    }
    RETURN_IF_FAILED(JoinWorker());
    std::lock_guard lock(mutex_);
    RETURN_IF_FAILED(CheckShutdown());
    if (!ResetEvent(stopEvent_.get())) {
        return LastError();
    }
    if (allocator_) {
        RETURN_IF_FAILED(allocator_->InitializeSampleAllocatorEx(2, 8, nullptr, type));
    }
    width_ = width;
    height_ = height;
    fps_ = numerator;
    interval_ = 10'000'000 / numerator;
    start_ = 0;
    delivered_ = 0;
    AddRef();
    worker_.reset(CreateThread(nullptr, 0, &MediaStream::Work, this, 0, nullptr));
    if (!worker_) {
        const HRESULT failure = LastError();
        Release();
        return failure;
    }
    state_ = MF_STREAM_STATE_RUNNING;
    PROPVARIANT time{};
    time.vt = VT_I8;
    time.hVal.QuadPart = MFGetSystemTime();
    return queue_->QueueEventParamVar(MEStreamStarted, GUID_NULL, S_OK, &time);
}

HRESULT MediaStream::Stop()
{
    RETURN_IF_FAILED(JoinWorker());
    std::lock_guard lock(mutex_);
    RETURN_IF_FAILED(CheckShutdown());
    ClearRequests();
    state_ = MF_STREAM_STATE_STOPPED;
    if (allocator_) {
        RETURN_IF_FAILED(allocator_->UninitializeSampleAllocator());
    }
    return queue_->QueueEventParamVar(MEStreamStopped, GUID_NULL, S_OK, nullptr);
}

HRESULT MediaStream::Shutdown()
{
    const HRESULT joined = JoinWorker();
    std::lock_guard lock(mutex_);
    RETURN_IF_FAILED(CheckShutdown());
    ClearRequests();
    state_ = MF_STREAM_STATE_STOPPED;
    const HRESULT result = queue_->Shutdown();
    queue_.Reset();
    source_.Reset();
    allocator_.Reset();
    return FAILED(joined) ? joined : result;
}

HRESULT MediaStream::SetAllocator(IUnknown* allocator)
{
    std::lock_guard lock(mutex_);
    RETURN_IF_FAILED(CheckShutdown());
    if (state_ == MF_STREAM_STATE_RUNNING) {
        return MF_E_INVALIDREQUEST;
    }
    return allocator->QueryInterface(IID_PPV_ARGS(&allocator_));
}

STDMETHODIMP MediaStream::GetMediaSource(IMFMediaSource** source)
{
    std::lock_guard lock(mutex_);
    RETURN_IF_FAILED(CheckShutdown());
    return source_.CopyTo(source);
}

STDMETHODIMP MediaStream::GetStreamDescriptor(IMFStreamDescriptor** descriptor)
{
    std::lock_guard lock(mutex_);
    RETURN_IF_FAILED(CheckShutdown());
    return descriptor_.CopyTo(descriptor);
}

STDMETHODIMP MediaStream::RequestSample(IUnknown* token)
{
    std::lock_guard lock(mutex_);
    RETURN_IF_FAILED(CheckShutdown());
    if (state_ != MF_STREAM_STATE_RUNNING) {
        return MF_E_MEDIA_SOURCE_WRONGSTATE;
    }
    if (fresh_ && Allowed(MFGetSystemTime(), false)) {
        const ComPtr<IMFSample> frame = std::move(fresh_);
        return Deliver(frame.Get(), token);
    }
    if (pendingCount_ == pending_.size()) {
        return MF_E_NOTACCEPTING;
    }
    pending_[(pendingHead_ + pendingCount_) % pending_.size()] = token;
    ++pendingCount_;
    return S_OK;
}

STDMETHODIMP MediaStream::SetStreamState(MF_STREAM_STATE state)
{
    MF_STREAM_STATE current = MF_STREAM_STATE_STOPPED;
    RETURN_IF_FAILED(GetStreamState(&current));
    if (state == current) {
        return S_OK;
    }
    if (state == MF_STREAM_STATE_STOPPED) {
        return Stop();
    }
    if (state != MF_STREAM_STATE_RUNNING) {
        return MF_E_INVALID_STATE_TRANSITION;
    }
    ComPtr<IMFMediaTypeHandler> handler;
    ComPtr<IMFMediaType> type;
    RETURN_IF_FAILED(descriptor_->GetMediaTypeHandler(&handler));
    RETURN_IF_FAILED(handler->GetCurrentMediaType(&type));
    return Start(type.Get());
}

STDMETHODIMP MediaStream::GetStreamState(MF_STREAM_STATE* state)
{
    std::lock_guard lock(mutex_);
    RETURN_IF_FAILED(CheckShutdown());
    *state = state_;
    return S_OK;
}

DWORD WINAPI MediaStream::Work(void* context)
{
    HMODULE module = nullptr;
    const bool pinned = GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS, reinterpret_cast<LPCWSTR>(&MediaStream::Work), &module) != FALSE;
    {
        ComPtr<MediaStream> stream;
        stream.Attach(static_cast<MediaStream*>(context));
        HRESULT result = S_OK;
        try {
            result = stream->Pump();
        } catch (const std::bad_alloc&) {
            result = E_OUTOFMEMORY;
        }
        if (FAILED(result)) {
            static_cast<void>(stream->QueueEvent(MEError, GUID_NULL, result, nullptr));
        }
    }
    if (pinned) {
        FreeLibraryAndExitThread(module, 0);
    }
    return 0;
}

HRESULT MediaStream::Pump()
{
    ComScope com;
    RETURN_IF_FAILED(com.Enter(COINIT_MULTITHREADED));
    UINT32 width = 0;
    UINT32 height = 0;
    UINT32 fps = 0;
    ComPtr<IMFVideoSampleAllocatorEx> allocator;
    {
        std::lock_guard lock(mutex_);
        width = width_;
        height = height_;
        fps = fps_;
        allocator = allocator_;
    }
    const LONGLONG interval = 10'000'000 / fps;
    const UniqueHandle timer(CreateWaitableTimerExW(nullptr, nullptr, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS));
    if (!timer) {
        return LastError();
    }
    DuetConnection connection;
    PacketParser parser;
    H264Decoder decoder;
    LONGLONG retryAt = 0;
    LONGLONG lastStreamFrame = 0;
    LONGLONG lastKeyFrameRequest = 0;
    ComPtr<IMFSample> lastStream;

    for (;;) {
        LONGLONG now = MFGetSystemTime();
        if (!connection.IsOpen() && now >= retryAt) {
            retryAt = now + RetryInterval;
            if (SUCCEEDED(connection.Open(width, height, fps))) {
                parser = {};
                decoder = {};
                RETURN_IF_FAILED(decoder.Initialize(nullptr));
            }
        }
        LARGE_INTEGER wait{};
        const LONGLONG due = NextDelivery();
        wait.QuadPart = due > now ? now - due : -(interval / 4);
        if (!SetWaitableTimer(timer.get(), &wait, 0, nullptr, nullptr, FALSE)) {
            return LastError();
        }
        const HANDLE handles[] = {stopEvent_.get(), timer.get(), connection.ReadEvent()};
        const DWORD signaled = WaitForMultipleObjects(connection.IsOpen() ? 3 : 2, handles, FALSE, INFINITE);
        if (signaled == WAIT_OBJECT_0) {
            return S_OK;
        }
        if (signaled == WAIT_FAILED) {
            return LastError();
        }
        now = MFGetSystemTime();
        if (signaled == WAIT_OBJECT_0 + 2) {
            std::span<const uint8_t> received;
            HRESULT result = connection.Receive(received);
            if (SUCCEEDED(result)) {
                result = parser.Feed(received.data(), received.size(), [&](uint8_t flags, int64_t pts, const uint8_t* payload, uint32_t size) -> HRESULT {
                    ComPtr<IMFSample> decoded;
                    const HRESULT decodeResult = decoder.Decode(flags, pts, payload, size, decoded);
                    if (decoder.WaitingForKeyFrame() && (flags & PacketCodecConfig) == 0 && now - lastKeyFrameRequest >= KeyFrameRequestInterval) {
                        lastKeyFrameRequest = now;
                        RETURN_IF_FAILED(connection.RequestKeyFrame());
                    }
                    if (FAILED(decodeResult) || !decoded) {
                        return S_OK;
                    }
                    ComPtr<IMFSample> frame;
                    RETURN_IF_FAILED(CopyDecoded(allocator.Get(), decoded.Get(), decoder.Geometry(), width, height, frame));
                    if (!frame) {
                        return S_OK;
                    }
                    lastStream = frame;
                    lastStreamFrame = MFGetSystemTime();
                    return Offer(frame);
                });
            }
            if (SUCCEEDED(result)) {
                result = connection.BeginRead();
            }
            if (FAILED(result)) {
                connection.Close();
            }
        }
        RETURN_IF_FAILED(ReleaseHeld());
        if (FillerDue()) {
            ComPtr<IMFSample> filler;
            RETURN_IF_FAILED(now - lastStreamFrame >= StreamTimeout || !lastStream ? CreatePlaceholder(allocator.Get(), width, height, filler)
                                                                                   : CopyFrame(allocator.Get(), lastStream.Get(), width, height, filler));
            if (filler) {
                RETURN_IF_FAILED(Offer(filler));
            }
        }
    }
}

HRESULT MediaStream::Offer(const ComPtr<IMFSample>& frame)
{
    std::lock_guard lock(mutex_);
    RETURN_IF_FAILED(CheckShutdown());
    if (pendingCount_ == 0 || !Allowed(MFGetSystemTime(), false)) {
        fresh_ = frame;
        return S_OK;
    }
    const ComPtr<IUnknown> token = std::move(pending_[pendingHead_]);
    pendingHead_ = (pendingHead_ + 1) % pending_.size();
    --pendingCount_;
    return Deliver(frame.Get(), token.Get());
}

HRESULT MediaStream::ReleaseHeld()
{
    std::lock_guard lock(mutex_);
    RETURN_IF_FAILED(CheckShutdown());
    if (!fresh_ || pendingCount_ == 0 || !Allowed(MFGetSystemTime(), false)) {
        return S_OK;
    }
    const ComPtr<IUnknown> token = std::move(pending_[pendingHead_]);
    pendingHead_ = (pendingHead_ + 1) % pending_.size();
    --pendingCount_;
    const ComPtr<IMFSample> frame = std::move(fresh_);
    return Deliver(frame.Get(), token.Get());
}

bool MediaStream::FillerDue()
{
    std::lock_guard lock(mutex_);
    return pendingCount_ > 0 && !fresh_ && Allowed(MFGetSystemTime(), true);
}

LONGLONG MediaStream::NextDelivery()
{
    std::lock_guard lock(mutex_);
    if (start_ == 0) {
        return 0;
    }
    return fresh_ ? start_ + (delivered_ - 1) * interval_ : start_ + delivered_ * interval_ + interval_ / 4;
}

LONGLONG MediaStream::Due(LONGLONG now) const
{
    return start_ == 0 ? 1 : (now - start_) / interval_ + 1;
}

bool MediaStream::Allowed(LONGLONG now, bool filler)
{
    if (start_ == 0) {
        return true;
    }
    delivered_ = (std::max)(delivered_, Due(now) - 1);
    return filler ? delivered_ < Due(now - interval_ / 4) : delivered_ < Due(now) + 1;
}

HRESULT MediaStream::Deliver(IMFSample* frame, IUnknown* token)
{
    const LONGLONG now = MFGetSystemTime();
    start_ = start_ == 0 ? now : start_;
    ++delivered_;
    RETURN_IF_FAILED(frame->SetSampleTime(now));
    RETURN_IF_FAILED(frame->SetSampleDuration(interval_));
    if (token != nullptr) {
        RETURN_IF_FAILED(frame->SetUnknown(MFSampleExtension_Token, token));
    }
    return queue_->QueueEventParamUnk(MEMediaSample, GUID_NULL, S_OK, frame);
}

HRESULT MediaStream::JoinWorker()
{
    UniqueHandle worker;
    {
        std::lock_guard lock(mutex_);
        worker = std::move(worker_);
    }
    if (!worker) {
        return S_OK;
    }
    if (!SetEvent(stopEvent_.get())) {
        return LastError();
    }
    return WaitForSingleObject(worker.get(), 2000) == WAIT_OBJECT_0 ? S_OK : HRESULT_FROM_WIN32(ERROR_TIMEOUT);
}

void MediaStream::ClearRequests()
{
    for (auto& token : pending_) {
        token.Reset();
    }
    pendingHead_ = 0;
    pendingCount_ = 0;
    fresh_.Reset();
}

}
