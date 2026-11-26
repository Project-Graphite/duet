#pragma once

#include "..\shared\Common.h"

#include <mfidl.h>
#include <wrl/client.h>

#include <mutex>

namespace duet {

template <typename Base>
class EventGenerator : public Base {
public:
    STDMETHODIMP BeginGetEvent(IMFAsyncCallback* callback, IUnknown* state) override
    {
        std::lock_guard lock(mutex_);
        RETURN_IF_FAILED(CheckShutdown());
        return queue_->BeginGetEvent(callback, state);
    }

    STDMETHODIMP EndGetEvent(IMFAsyncResult* result, IMFMediaEvent** event) override
    {
        std::lock_guard lock(mutex_);
        RETURN_IF_FAILED(CheckShutdown());
        return queue_->EndGetEvent(result, event);
    }

    STDMETHODIMP GetEvent(DWORD flags, IMFMediaEvent** event) override
    {
        Microsoft::WRL::ComPtr<IMFMediaEventQueue> queue;
        {
            std::lock_guard lock(mutex_);
            RETURN_IF_FAILED(CheckShutdown());
            queue = queue_;
        }
        return queue->GetEvent(flags, event);
    }

    STDMETHODIMP QueueEvent(MediaEventType type, REFGUID extendedType, HRESULT status, const PROPVARIANT* value) override
    {
        std::lock_guard lock(mutex_);
        RETURN_IF_FAILED(CheckShutdown());
        return queue_->QueueEventParamVar(type, extendedType, status, value);
    }

protected:
    HRESULT CheckShutdown() const noexcept
    {
        return queue_ ? S_OK : MF_E_SHUTDOWN;
    }

    std::mutex mutex_;
    Microsoft::WRL::ComPtr<IMFMediaEventQueue> queue_;
};

}
