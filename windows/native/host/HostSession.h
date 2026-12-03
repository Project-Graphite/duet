#pragma once

#include "HostProtocol.h"

#include <bcrypt.h>

#include <atomic>
#include <cstring>
#include <functional>
#include <memory>
#include <mutex>
#include <string>
#include <vector>

namespace duet::host {

class VideoSink {
public:
    virtual ~VideoSink() = default;
    virtual int Packet(uint8_t flags, int64_t pts, const uint8_t* data, int32_t size) = 0;
    virtual void Withheld() = 0;
    virtual void Ended(uint8_t reason) = 0;
};

class DesktopBackend {
public:
    virtual ~DesktopBackend() = default;
    virtual bool Start(const StartData& start, const std::vector<std::wstring>& monitors, VideoSink& sink) = 0;
    virtual void KeyFrame() = 0;
    virtual void LocalCursor(bool local) = 0;
    virtual void Pointer(const PointerData& pointer) = 0;
    virtual void Key(uint16_t key, const uint16_t* modifiers, size_t count) = 0;
    virtual void Text(const wchar_t* text, size_t length) = 0;
    virtual void Release() = 0;
    virtual void Stop() = 0;
};

class VideoWriter final : public VideoSink {
public:
    VideoWriter(HANDLE pipe, std::function<void(bool)> delivering) : pipe_(pipe), delivering_(std::move(delivering)) {}

    int Packet(uint8_t flags, int64_t pts, const uint8_t* data, int32_t size) override
    {
        std::lock_guard lock(gate_);
        if (ended_) return 0;
        if (size < 1 || !Frame(pipe_, flags, pts, data, static_cast<uint32_t>(size))) failed_ = true;
        else if ((flags & ~PacketKeyFrame) == 0) Deliver(true);
        return 0;
    }

    void Withheld() override
    {
        std::lock_guard lock(gate_);
        Deliver(false);
    }

    void Ended(uint8_t reason) override
    {
        std::lock_guard lock(gate_);
        if (ended_.exchange(true)) return;
        Deliver(false);
        Frame(pipe_, PacketEnd, 0, &reason, 1);
    }

    bool Alive() const { return !ended_ && !failed_; }

private:
    void Deliver(bool on)
    {
        if (shown_ == on) return;
        shown_ = on;
        delivering_(on);
    }

    HANDLE pipe_;
    std::function<void(bool)> delivering_;
    bool shown_ = false;
    std::mutex gate_;
    std::atomic<bool> ended_{false}, failed_{false};
};

struct SessionPaths {
    std::wstring prefix;
    DWORD session;
    std::wstring nonce;
    std::wstring userSid;
};

inline std::wstring ClientAccess(const std::wstring& sid, const wchar_t* mask)
{
    return L"D:P(A;;GA;;;SY)(A;;" + std::wstring(mask) + L";;;" + sid + L")";
}

template<typename Continue>
bool ReadCommand(HANDLE pipe, uint8_t& type, std::vector<uint8_t>& payload, Continue keepWaiting)
{
    uint16_t size = 0;
    if (!Read(pipe, &type, 1, INFINITE, keepWaiting) || !Read(pipe, &size, 2) || size > MaxCommand) return false;
    payload.resize(size);
    return !size || Read(pipe, payload.data(), size);
}

inline bool Apply(DesktopBackend& backend, uint8_t type, const std::vector<uint8_t>& payload)
{
    switch (type) {
    case CommandPointer: {
        PointerData pointer;
        if (payload.size() != sizeof pointer) return false;
        std::memcpy(&pointer, payload.data(), sizeof pointer);
        if (ValidPointer(pointer.x, pointer.y, pointer.button, pointer.down, pointer.dx, pointer.dy)) backend.Pointer(pointer);
        return true;
    }
    case CommandKey: {
        if (payload.size() < 2 || payload.size() > 10 || payload.size() % 2) return false;
        uint16_t codes[5]{};
        std::memcpy(codes, payload.data(), payload.size());
        const size_t count = payload.size() / 2 - 1;
        if (ValidKey(codes[0], codes + 1, count)) backend.Key(codes[0], codes + 1, count);
        return true;
    }
    case CommandText: {
        if (payload.empty() || payload.size() % 2) return false;
        std::wstring text(payload.size() / 2, L'\0');
        std::memcpy(text.data(), payload.data(), payload.size());
        if (ValidText(text.c_str(), text.size())) backend.Text(text.c_str(), text.size());
        return true;
    }
    case CommandRelease:
        if (!payload.empty()) return false;
        backend.Release();
        return true;
    case CommandKeyFrame:
        if (!payload.empty()) return false;
        backend.KeyFrame();
        return true;
    case CommandLocalCursor:
        if (payload.size() != 1) return false;
        backend.LocalCursor(payload[0] != 0);
        return true;
    default:
        return false;
    }
}

template<typename Verified, typename Streaming, typename Continue>
bool RunDesktopSession(const SessionPaths& where, DesktopBackend& backend, Verified verified, Streaming streaming, Continue keepRunning)
{
    const auto base = PipePath(where.prefix, DesktopName(where.session, where.nonce));
    const auto commands = Pipe(base, ClientAccess(where.userSid, L"0x12008b").c_str(), PIPE_ACCESS_DUPLEX);
    const auto video = Pipe(base + L".Video", ClientAccess(where.userSid, L"0x120089").c_str(), PIPE_ACCESS_OUTBOUND, VideoBuffer);
    if (!commands || !video) return false;
    const ULONGLONG expires = GetTickCount64() + 5000;
    const auto waiting = [&] { return keepRunning() && GetTickCount64() < expires; };
    if (!Connect(commands.get(), waiting) || !Connect(video.get(), waiting)) return false;

    VideoWriter writer(video.get(), streaming);
    const auto alive = [&] { return keepRunning() && writer.Alive(); };
    uint8_t type = 0;
    std::vector<uint8_t> payload;
    StartData start{};
    if (!ReadCommand(commands.get(), type, payload, waiting) || type != CommandStart || payload.size() < sizeof start ||
        (payload.size() - sizeof start) % sizeof start.monitor != 0 ||
        payload.size() > sizeof start + (MaxMonitors - 1) * sizeof start.monitor) return false;
    DWORD videoClient = 0;
    const DWORD client = verified(commands.get());
    if (!client || !GetNamedPipeClientProcessId(video.get(), &videoClient) || videoClient != client) return false;
    std::memcpy(&start, payload.data(), sizeof start);
    start.monitor[31] = start.phone[63] = L'\0';
    std::vector<std::wstring> monitors{start.monitor};
    for (size_t offset = sizeof start; offset < payload.size(); offset += sizeof start.monitor) {
        wchar_t name[32];
        std::memcpy(name, payload.data() + offset, sizeof name);
        name[31] = L'\0';
        monitors.emplace_back(name);
    }
    if (!ValidStart(start.width, start.height, start.fps, start.bitrate) ||
        std::any_of(monitors.begin(), monitors.end(), [](const std::wstring& monitor) { return monitor.empty(); }) ||
        !backend.Start(start, monitors, writer)) {
        writer.Ended(EndUnavailable);
        return false;
    }
    bool valid = true;
    while (valid && ReadCommand(commands.get(), type, payload, alive)) valid = Apply(backend, type, payload);
    writer.Ended(keepRunning() ? EndUnavailable : EndSessionChanged);
    backend.Stop();
    return true;
}

class Helper {
public:
    virtual ~Helper() = default;
    virtual DWORD Pid() const = 0;
    virtual bool Alive() = 0;
    virtual bool Streaming() = 0;
    virtual void Terminate(DWORD graceMs) = 0;
};

class ServicePlatform {
public:
    virtual ~ServicePlatform() = default;
    virtual bool Enabled() = 0;
    virtual DWORD Console() = 0;
    virtual Caller Verify(HANDLE pipe) = 0;
    virtual std::unique_ptr<Helper> Launch(const Caller& caller, const std::wstring& nonce) = 0;
    virtual void SendSas() = 0;
};

inline std::wstring RandomNonce()
{
    uint8_t bytes[16];
    if (BCryptGenRandom(nullptr, bytes, sizeof bytes, BCRYPT_USE_SYSTEM_PREFERRED_RNG) != 0) return {};
    constexpr wchar_t digits[] = L"0123456789abcdef";
    std::wstring nonce;
    for (const auto byte : bytes) {
        nonce += digits[byte >> 4];
        nonce += digits[byte & 15];
    }
    return nonce;
}

template<typename Stopping>
void ServeControl(HANDLE pipe, ServicePlatform& platform, Stopping stopping, ULONGLONG& lastSas)
{
    if (!platform.Enabled()) return;
    uint8_t message = 0;
    if (!Read(pipe, &message, 1) || message != ControlOpen) return;
    const auto caller = platform.Verify(pipe);
    if (!caller.process) return;
    const auto nonce = RandomNonce();
    const auto helper = nonce.empty() ? nullptr : platform.Launch(caller, nonce);
    if (!helper) return;
    Opened opened{helper->Pid(), {}};
    for (size_t i = 0; i < nonce.size(); ++i) opened.nonce[i] = static_cast<char>(nonce[i]);
    const auto serving = [&] { return !stopping() && platform.Enabled() && caller.Current(platform.Console()) && helper->Alive(); };
    if (Write(pipe, &opened, sizeof opened)) {
        while (Read(pipe, &message, 1, INFINITE, serving) && message == ControlSas) {
            const ULONGLONG now = GetTickCount64();
            if (!SasAllowed(serving() && helper->Streaming(), now, lastSas)) continue;
            lastSas = now;
            platform.SendSas();
        }
    }
    helper->Terminate(serving() ? 500 : 0);
}

template<typename Stopping>
void ServeForever(HANDLE pipe, ServicePlatform& platform, Stopping stopping)
{
    ULONGLONG lastSas = 0;
    while (!stopping()) {
        const bool connected = Connect(pipe, [&] { return !stopping(); });
        if (connected) ServeControl(pipe, platform, stopping, lastSas);
        DisconnectNamedPipe(pipe);
        if (!connected && !stopping()) Sleep(100);
    }
}

}
