#include "MediaSource.h"

using Microsoft::WRL::ComPtr;

namespace duet {

HRESULT MediaSource::RuntimeClassInitialize(IMFAttributes* attributes)
{
    RETURN_IF_FAILED(mediaFoundation_.Enter());
    RETURN_IF_FAILED(MFCreateAttributes(&attributes_, 4));
    if (attributes != nullptr) {
        RETURN_IF_FAILED(attributes->CopyAllItems(attributes_.Get()));
    }
    RETURN_IF_FAILED(MFCreateEventQueue(&queue_));
    RETURN_IF_FAILED(Microsoft::WRL::MakeAndInitialize<MediaStream>(&stream_, static_cast<IMFMediaSource*>(this)));
    ComPtr<IMFStreamDescriptor> stream;
    RETURN_IF_FAILED(stream_->GetStreamDescriptor(&stream));
    IMFStreamDescriptor* streams[] = {stream.Get()};
    RETURN_IF_FAILED(MFCreatePresentationDescriptor(ARRAYSIZE(streams), streams, &descriptor_));
    return descriptor_->SelectStream(0);
}

STDMETHODIMP MediaSource::GetCharacteristics(DWORD* characteristics)
{
    std::lock_guard lock(mutex_);
    RETURN_IF_FAILED(CheckShutdown());
    *characteristics = MFMEDIASOURCE_IS_LIVE;
    return S_OK;
}

STDMETHODIMP MediaSource::CreatePresentationDescriptor(IMFPresentationDescriptor** descriptor)
{
    std::lock_guard lock(mutex_);
    RETURN_IF_FAILED(CheckShutdown());
    return descriptor_->Clone(descriptor);
}

STDMETHODIMP MediaSource::Start(IMFPresentationDescriptor* descriptor, const GUID* timeFormat, const PROPVARIANT* startPosition)
{
    if (descriptor == nullptr || startPosition == nullptr) {
        return E_INVALIDARG;
    }
    if (timeFormat != nullptr && *timeFormat != GUID_NULL) {
        return MF_E_UNSUPPORTED_TIME_FORMAT;
    }
    std::lock_guard lock(mutex_);
    RETURN_IF_FAILED(CheckShutdown());
    BOOL selected = FALSE;
    ComPtr<IMFStreamDescriptor> stream;
    RETURN_IF_FAILED(descriptor->GetStreamDescriptorByIndex(0, &selected, &stream));
    DWORD identifier = 0;
    RETURN_IF_FAILED(stream->GetStreamIdentifier(&identifier));
    if (identifier != 0) {
        return MF_E_INVALIDSTREAMNUMBER;
    }
    if (selected) {
        ComPtr<IMFMediaTypeHandler> handler;
        ComPtr<IMFMediaType> type;
        RETURN_IF_FAILED(stream->GetMediaTypeHandler(&handler));
        RETURN_IF_FAILED(handler->GetCurrentMediaType(&type));
        RETURN_IF_FAILED(descriptor_->SelectStream(0));
        RETURN_IF_FAILED(queue_->QueueEventParamUnk(streamSelected_ ? MEUpdatedStream : MENewStream, GUID_NULL, S_OK, static_cast<IMFMediaStream*>(stream_.Get())));
        RETURN_IF_FAILED(stream_->Start(type.Get()));
    } else if (streamSelected_) {
        RETURN_IF_FAILED(descriptor_->DeselectStream(0));
        RETURN_IF_FAILED(stream_->Stop());
    }
    streamSelected_ = selected != FALSE;
    PROPVARIANT time{};
    time.vt = VT_I8;
    time.hVal.QuadPart = MFGetSystemTime();
    return queue_->QueueEventParamVar(MESourceStarted, GUID_NULL, S_OK, &time);
}

STDMETHODIMP MediaSource::Stop()
{
    std::lock_guard lock(mutex_);
    RETURN_IF_FAILED(CheckShutdown());
    if (streamSelected_) {
        RETURN_IF_FAILED(stream_->Stop());
    }
    return queue_->QueueEventParamVar(MESourceStopped, GUID_NULL, S_OK, nullptr);
}

STDMETHODIMP MediaSource::Pause()
{
    std::lock_guard lock(mutex_);
    RETURN_IF_FAILED(CheckShutdown());
    return MF_E_INVALID_STATE_TRANSITION;
}

STDMETHODIMP MediaSource::Shutdown()
{
    std::lock_guard lock(mutex_);
    RETURN_IF_FAILED(CheckShutdown());
    const HRESULT streamResult = stream_->Shutdown();
    const HRESULT queueResult = queue_->Shutdown();
    queue_.Reset();
    stream_.Reset();
    descriptor_.Reset();
    return FAILED(streamResult) ? streamResult : queueResult;
}

STDMETHODIMP MediaSource::GetSourceAttributes(IMFAttributes** attributes)
{
    std::lock_guard lock(mutex_);
    RETURN_IF_FAILED(CheckShutdown());
    return attributes_.CopyTo(attributes);
}

STDMETHODIMP MediaSource::GetStreamAttributes(DWORD streamIdentifier, IMFAttributes** attributes)
{
    std::lock_guard lock(mutex_);
    RETURN_IF_FAILED(CheckShutdown());
    if (streamIdentifier != 0) {
        return MF_E_INVALIDSTREAMNUMBER;
    }
    ComPtr<IMFStreamDescriptor> stream;
    RETURN_IF_FAILED(stream_->GetStreamDescriptor(&stream));
    return stream.CopyTo(attributes);
}

STDMETHODIMP MediaSource::SetD3DManager(IUnknown*)
{
    std::lock_guard lock(mutex_);
    return CheckShutdown();
}

STDMETHODIMP MediaSource::GetService(REFGUID, REFIID, LPVOID* object)
{
    *object = nullptr;
    std::lock_guard lock(mutex_);
    RETURN_IF_FAILED(CheckShutdown());
    return MF_E_UNSUPPORTED_SERVICE;
}

STDMETHODIMP MediaSource::SetDefaultAllocator(DWORD outputStreamIdentifier, IUnknown* allocator)
{
    std::lock_guard lock(mutex_);
    RETURN_IF_FAILED(CheckShutdown());
    if (outputStreamIdentifier != 0) {
        return MF_E_INVALIDSTREAMNUMBER;
    }
    return stream_->SetAllocator(allocator);
}

STDMETHODIMP MediaSource::GetAllocatorUsage(DWORD outputStreamIdentifier, DWORD* inputStreamIdentifier, MFSampleAllocatorUsage* usage)
{
    std::lock_guard lock(mutex_);
    RETURN_IF_FAILED(CheckShutdown());
    if (outputStreamIdentifier != 0) {
        return MF_E_INVALIDSTREAMNUMBER;
    }
    *inputStreamIdentifier = outputStreamIdentifier;
    *usage = MFSampleAllocatorUsage_UsesProvidedAllocator;
    return S_OK;
}

STDMETHODIMP MediaSource::KsProperty(PKSPROPERTY, ULONG, LPVOID, ULONG, ULONG*)
{
    return HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND);
}

STDMETHODIMP MediaSource::KsMethod(PKSMETHOD, ULONG, LPVOID, ULONG, ULONG*)
{
    return HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND);
}

STDMETHODIMP MediaSource::KsEvent(PKSEVENT, ULONG, LPVOID, ULONG, ULONG*)
{
    return HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND);
}

}
