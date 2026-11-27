#pragma once

#include "EventGenerator.h"

#include <wrl/implements.h>

#include <array>

namespace duet {

class MediaStream : public EventGenerator<Microsoft::WRL::RuntimeClass<Microsoft::WRL::RuntimeClassFlags<Microsoft::WRL::ClassicCom>,
                        Microsoft::WRL::ChainInterfaces<IMFMediaStream2, IMFMediaStream, IMFMediaEventGenerator>>> {
public:
    HRESULT RuntimeClassInitialize(IMFMediaSource* source);
    HRESULT Start(IMFMediaType* type);
    HRESULT Stop();
    HRESULT Shutdown();
    HRESULT SetAllocator(IUnknown* allocator);

    STDMETHODIMP GetMediaSource(IMFMediaSource** source) override;
    STDMETHODIMP GetStreamDescriptor(IMFStreamDescriptor** descriptor) override;
    STDMETHODIMP RequestSample(IUnknown* token) override;
    STDMETHODIMP SetStreamState(MF_STREAM_STATE state) override;
    STDMETHODIMP GetStreamState(MF_STREAM_STATE* state) override;

private:
    static DWORD WINAPI Work(void* context);
    HRESULT Pump();
    HRESULT Offer(const Microsoft::WRL::ComPtr<IMFSample>& frame);
    HRESULT ReleaseHeld();
    bool FillerDue();
    LONGLONG NextDelivery();
    LONGLONG Due(LONGLONG now) const;
    bool Allowed(LONGLONG now, bool filler);
    HRESULT Deliver(IMFSample* frame, IUnknown* token);
    HRESULT JoinWorker();
    void ClearRequests();

    Microsoft::WRL::ComPtr<IMFMediaSource> source_;
    Microsoft::WRL::ComPtr<IMFStreamDescriptor> descriptor_;
    Microsoft::WRL::ComPtr<IMFVideoSampleAllocatorEx> allocator_;
    MF_STREAM_STATE state_ = MF_STREAM_STATE_STOPPED;
    UINT32 width_ = 0;
    UINT32 height_ = 0;
    UINT32 fps_ = 30;
    LONGLONG interval_ = 10'000'000 / 30;
    LONGLONG start_ = 0;
    LONGLONG delivered_ = 0;
    std::array<Microsoft::WRL::ComPtr<IUnknown>, 32> pending_;
    size_t pendingHead_ = 0;
    size_t pendingCount_ = 0;
    Microsoft::WRL::ComPtr<IMFSample> fresh_;
    UniqueHandle stopEvent_;
    UniqueHandle worker_;
};

}
