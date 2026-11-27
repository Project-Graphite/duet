#pragma once

#include "..\shared\Common.h"

#include <array>
#include <functional>
#include <initializer_list>
#include <memory>
#include <mutex>
#include <span>
#include <thread>

namespace duet {

class CameraLink {
public:
    using Listener = std::function<void(int32_t kind, uint32_t client, uint32_t width, uint32_t height, uint32_t fps, DWORD process)>;

    CameraLink();
    CameraLink(const CameraLink&) = delete;
    CameraLink& operator=(const CameraLink&) = delete;
    ~CameraLink();

    HRESULT Start(Listener listener, const wchar_t* pipeName);
    HRESULT Push(uint8_t flags, int64_t ptsMicroseconds, const uint8_t* data, uint32_t size);
    HRESULT Send(std::initializer_list<std::span<const uint8_t>> parts);
    void Stop() noexcept;

private:
    struct Client;
    struct Event {
        int32_t kind;
        uint32_t client;
        uint32_t width;
        uint32_t height;
        uint32_t fps;
        DWORD process;
    };

    void Run();
    HRESULT Listen(DWORD flags);
    HRESULT Complete(Client& client, Event* events, size_t& eventCount);

    Listener listener_;
    const wchar_t* pipeName_ = nullptr;
    std::mutex mutex_;
    std::array<std::unique_ptr<Client>, 4> clients_;
    std::unique_ptr<Client> listening_;
    std::unique_ptr<void, decltype(&LocalFree)> security_{nullptr, &LocalFree};
    UniqueHandle stopEvent_;
    std::thread worker_;
    uint32_t nextClient_ = 1;
};

}
