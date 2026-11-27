#include "CameraLink.h"
#include "duet_media.h"

#include <sddl.h>

#include <algorithm>
#include <cstring>
#include <iterator>
#include <new>
#include <string>

namespace duet {

struct CameraLink::Client {
    Client() = default;
    Client(const Client&) = delete;
    Client& operator=(const Client&) = delete;
    ~Client()
    {
        if (pending) {
            CancelIoEx(pipe.get(), &overlapped);
            DWORD ignored = 0;
            GetOverlappedResult(pipe.get(), &overlapped, &ignored, TRUE);
        }
    }

    HRESULT BeginRead()
    {
        overlapped = {};
        overlapped.hEvent = event.get();
        if (!ReadFile(pipe.get(), buffer + buffered, sizeof buffer - buffered, nullptr, &overlapped) && GetLastError() != ERROR_IO_PENDING) {
            return LastError();
        }
        pending = true;
        return S_OK;
    }

    UniqueHandle pipe;
    UniqueHandle event;
    UniqueHandle writeEvent;
    OVERLAPPED overlapped{};
    bool pending = false;
    uint8_t buffer[16]{};
    DWORD buffered = 0;
    uint32_t id = 0;
    DWORD process = 0;
    bool opened = false;
    bool failed = false;
};

CameraLink::CameraLink() = default;

CameraLink::~CameraLink()
{
    Stop();
}

HRESULT CameraLink::Start(Listener listener, const wchar_t* pipeName)
{
    listener_ = std::move(listener);
    pipeName_ = pipeName;
    HANDLE token = nullptr;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &token)) {
        return LastError();
    }
    const UniqueHandle tokenHandle(token);
    alignas(TOKEN_USER) BYTE user[sizeof(TOKEN_USER) + SECURITY_MAX_SID_SIZE];
    DWORD length = 0;
    if (!GetTokenInformation(token, TokenUser, user, sizeof user, &length)) {
        return LastError();
    }
    LPWSTR sid = nullptr;
    if (!ConvertSidToStringSidW(reinterpret_cast<TOKEN_USER*>(user)->User.Sid, &sid)) {
        return LastError();
    }
    const std::unique_ptr<void, decltype(&LocalFree)> sidText(sid, &LocalFree);
    const std::wstring sddl = std::wstring(L"O:") + sid + L"D:P(A;;GA;;;" + sid + L")(A;;0x100083;;;LS)(A;;0x100083;;;SY)";
    PSECURITY_DESCRIPTOR descriptor = nullptr;
    if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl.c_str(), SDDL_REVISION_1, &descriptor, nullptr)) {
        return LastError();
    }
    security_.reset(descriptor);
    stopEvent_.reset(CreateEventW(nullptr, TRUE, FALSE, nullptr));
    if (!stopEvent_) {
        return LastError();
    }
    RETURN_IF_FAILED(Listen(FILE_FLAG_FIRST_PIPE_INSTANCE));
    worker_ = std::thread([this] { Run(); });
    return S_OK;
}

HRESULT CameraLink::Push(uint8_t flags, int64_t ptsMicroseconds, const uint8_t* data, uint32_t size)
{
    if (size > MaxPacketPayload || (flags & ~(PacketCodecConfig | PacketKeyFrame)) != 0) {
        return E_INVALIDARG;
    }
    uint8_t header[PacketHeaderSize];
    header[0] = flags;
    WriteBigEndian64(header + 1, ptsMicroseconds);
    WriteBigEndian32(header + 9, size);
    return Send({{header, sizeof header}, {data, size}});
}

HRESULT CameraLink::Send(std::initializer_list<std::span<const uint8_t>> parts)
{
    std::lock_guard lock(mutex_);
    HRESULT result = S_FALSE;
    for (const auto& client : clients_) {
        if (!client || !client->opened || client->failed) {
            continue;
        }
        HRESULT sent = S_OK;
        for (const auto& part : parts) {
            if (SUCCEEDED(sent) && !part.empty()) {
                sent = WritePipe(client->pipe.get(), client->writeEvent.get(), part.data(), static_cast<DWORD>(part.size()), 250);
            }
        }
        if (FAILED(sent)) {
            client->failed = true;
            CancelIoEx(client->pipe.get(), &client->overlapped);
        } else {
            result = S_OK;
        }
    }
    return result;
}

void CameraLink::Stop() noexcept
{
    if (worker_.joinable()) {
        SetEvent(stopEvent_.get());
        worker_.join();
    }
}

HRESULT CameraLink::Listen(DWORD flags)
{
    std::unique_ptr<Client> client(new (std::nothrow) Client);
    if (!client) {
        return E_OUTOFMEMORY;
    }
    client->event.reset(CreateEventW(nullptr, TRUE, FALSE, nullptr));
    client->writeEvent.reset(CreateEventW(nullptr, TRUE, FALSE, nullptr));
    if (!client->event || !client->writeEvent) {
        return LastError();
    }
    SECURITY_ATTRIBUTES attributes{sizeof attributes, security_.get(), FALSE};
    const HANDLE pipe = CreateNamedPipeW(pipeName_, PIPE_ACCESS_DUPLEX | FILE_FLAG_OVERLAPPED | flags,
        PIPE_TYPE_BYTE | PIPE_READMODE_BYTE | PIPE_WAIT | PIPE_REJECT_REMOTE_CLIENTS, static_cast<DWORD>(clients_.size()) + 1, 1 << 20, 4096, 0, &attributes);
    if (pipe == INVALID_HANDLE_VALUE) {
        return LastError();
    }
    client->pipe.reset(pipe);
    client->overlapped.hEvent = client->event.get();
    if (ConnectNamedPipe(pipe, &client->overlapped)) {
        SetEvent(client->event.get());
    } else if (GetLastError() == ERROR_IO_PENDING) {
        client->pending = true;
    } else if (GetLastError() == ERROR_PIPE_CONNECTED) {
        SetEvent(client->event.get());
    } else {
        return LastError();
    }
    listening_ = std::move(client);
    return S_OK;
}

void CameraLink::Run()
{
    for (;;) {
        HANDLE handles[2 + std::tuple_size_v<decltype(clients_)>] = {stopEvent_.get()};
        Client* owners[std::size(handles)] = {};
        DWORD count = 1;
        DWORD timeout = INFINITE;
        {
            std::lock_guard lock(mutex_);
            if (!listening_ && FAILED(Listen(0))) {
                timeout = 500;
            }
            if (listening_) {
                owners[count] = listening_.get();
                handles[count++] = listening_->event.get();
            }
            for (const auto& client : clients_) {
                if (client) {
                    owners[count] = client.get();
                    handles[count++] = client->event.get();
                }
            }
        }
        const DWORD signaled = WaitForMultipleObjects(count, handles, FALSE, timeout);
        if (signaled == WAIT_TIMEOUT) {
            continue;
        }
        if (signaled == WAIT_OBJECT_0 || signaled >= WAIT_OBJECT_0 + count) {
            break;
        }
        Event events[17];
        size_t eventCount = 0;
        {
            std::lock_guard lock(mutex_);
            Client* owner = owners[signaled - WAIT_OBJECT_0];
            if (owner == listening_.get()) {
                std::unique_ptr<Client> accepted = std::move(listening_);
                accepted->pending = false;
                DWORD ignored = 0;
                const auto slot = std::find(clients_.begin(), clients_.end(), nullptr);
                if (GetOverlappedResult(accepted->pipe.get(), &accepted->overlapped, &ignored, FALSE) && slot != clients_.end() && SUCCEEDED(accepted->BeginRead())) {
                    accepted->id = nextClient_++;
                    GetNamedPipeClientProcessId(accepted->pipe.get(), &accepted->process);
                    *slot = std::move(accepted);
                }
            } else {
                const auto slot = std::find_if(clients_.begin(), clients_.end(), [owner](const auto& client) { return client.get() == owner; });
                if (FAILED(Complete(*owner, events, eventCount))) {
                    if (owner->opened) {
                        events[eventCount++] = {DUET_CAMERA_CLOSED, owner->id, 0, 0, 0, owner->process};
                    }
                    slot->reset();
                }
            }
        }
        for (size_t index = 0; index < eventCount; ++index) {
            listener_(events[index].kind, events[index].client, events[index].width, events[index].height, events[index].fps, events[index].process);
        }
    }
    std::lock_guard lock(mutex_);
    listening_.reset();
    for (auto& client : clients_) {
        client.reset();
    }
}

HRESULT CameraLink::Complete(Client& client, Event* events, size_t& eventCount)
{
    client.pending = false;
    DWORD received = 0;
    if (!GetOverlappedResult(client.pipe.get(), &client.overlapped, &received, FALSE)) {
        return LastError();
    }
    client.buffered += received;
    while (client.buffered > 0) {
        DWORD consumed = 1;
        if (client.buffer[0] == CameraMessageOpened || client.buffer[0] == CameraMessageOpenedAtRate) {
            const bool rated = client.buffer[0] == CameraMessageOpenedAtRate;
            consumed = rated ? CameraOpenedAtRateSize : CameraOpenedSize;
            if (client.buffered < consumed) {
                break;
            }
            const uint32_t width = ReadBigEndian32(client.buffer + 1);
            const uint32_t height = ReadBigEndian32(client.buffer + 5);
            const uint32_t fps = rated ? ReadBigEndian32(client.buffer + 9) : 30;
            if (client.opened || !((width == 1920 && height == 1080) || (width == 1280 && height == 720)) || (fps != 30 && fps != 60)) {
                return HRESULT_FROM_WIN32(ERROR_INVALID_DATA);
            }
            client.opened = true;
            events[eventCount++] = {DUET_CAMERA_OPENED, client.id, width, height, fps, client.process};
        } else if (client.buffer[0] == CameraMessageKeyFrame) {
            events[eventCount++] = {DUET_CAMERA_KEY_FRAME_NEEDED, client.id, 0, 0, 0, client.process};
        } else {
            return HRESULT_FROM_WIN32(ERROR_INVALID_DATA);
        }
        client.buffered -= consumed;
        std::memmove(client.buffer, client.buffer + consumed, client.buffered);
    }
    return client.BeginRead();
}

}
