#pragma once

#include "HostPolicy.h"
#include "../shared/Common.h"

#include <sddl.h>
#include <wtsapi32.h>

#include <intrin.h>

#include <algorithm>
#include <string>
#include <vector>

namespace duet::host {

inline constexpr wchar_t ServiceName[] = L"DuetHost";
inline constexpr wchar_t ProductPrefix[] = L"ProjectGraphite.Duet.";
inline constexpr wchar_t TestPrefix[] = L"ProjectGraphite.Duet.Test.";
inline constexpr wchar_t ServiceAccess[] = L"D:P(A;;GA;;;SY)(A;;GA;;;BA)(A;;0x12008b;;;AU)";
inline constexpr wchar_t IntegrityLabel[] = L"S:(ML;;NWNRNX;;;ME)";
inline constexpr DWORD Timeout = 1500;
inline constexpr DWORD VideoBuffer = 1 << 20;
inline constexpr uint8_t ControlOpen = 1, ControlSas = 2;
inline constexpr uint8_t CommandStart = 1, CommandPointer = 2, CommandKey = 3, CommandText = 4, CommandRelease = 5,
    CommandKeyFrame = 6, CommandLocalCursor = 7;
inline constexpr uint8_t PacketEnd = 4;
inline constexpr uint8_t EndUnavailable = 0, EndMonitorLost = 1, EndSessionChanged = 2, EndTimeout = 3, EndNoNotice = 4;
inline constexpr uint16_t MaxCommand = 1024;
inline constexpr size_t MaxMonitors = 8;

struct StartData {
    int32_t width, height, fps, bitrate;
    wchar_t monitor[32], phone[64];
};

struct PointerData {
    double x, y;
    int32_t button, down, dx, dy;
};

struct Opened {
    uint32_t pid;
    char nonce[32];
};

static_assert(sizeof(StartData) == 208 && sizeof(PointerData) == 32 && sizeof(Opened) == 36);

struct LocalCloser {
    void operator()(void* value) const noexcept { if (value) LocalFree(value); }
};
using LocalMemory = std::unique_ptr<void, LocalCloser>;

inline std::wstring Directory()
{
    std::wstring path(32768, L'\0');
    const DWORD length = GetModuleFileNameW(nullptr, path.data(), static_cast<DWORD>(path.size()));
    if (!length || length >= path.size()) return {};
    path.resize(path.rfind(L'\\') + 1);
    return path;
}

inline std::wstring PipePath(const std::wstring& prefix, const std::wstring& name)
{
    return LR"(\\.\pipe\)" + prefix + name;
}

inline std::wstring DesktopName(DWORD session, const std::wstring& nonce)
{
    return L"Desktop." + std::to_wstring(session) + L"." + nonce;
}

inline std::wstring StreamingName(const std::wstring& nonce)
{
    return L"Global\\ProjectGraphite.Duet.Streaming." + nonce;
}

inline UniqueHandle Pipe(const std::wstring& path, const wchar_t* access, DWORD direction, DWORD outBuffer = 4096)
{
    PSECURITY_DESCRIPTOR raw = nullptr;
    if (!ConvertStringSecurityDescriptorToSecurityDescriptorW((std::wstring(access) + IntegrityLabel).c_str(), SDDL_REVISION_1, &raw, nullptr)) return {};
    const LocalMemory descriptor(raw);
    SECURITY_ATTRIBUTES security{sizeof security, descriptor.get(), FALSE};
    const auto pipe = CreateNamedPipeW(path.c_str(), direction | FILE_FLAG_FIRST_PIPE_INSTANCE | FILE_FLAG_OVERLAPPED,
        PIPE_TYPE_BYTE | PIPE_READMODE_BYTE | PIPE_WAIT | PIPE_REJECT_REMOTE_CLIENTS, 1, outBuffer, 4096, 0, &security);
    return UniqueHandle(pipe == INVALID_HANDLE_VALUE ? nullptr : pipe);
}

template<typename Continue>
bool Connect(HANDLE pipe, Continue keepWaiting)
{
    const UniqueHandle event(CreateEventW(nullptr, TRUE, FALSE, nullptr));
    if (!event) return false;
    OVERLAPPED io{};
    io.hEvent = event.get();
    if (ConnectNamedPipe(pipe, &io)) return true;
    const auto error = GetLastError();
    if (error == ERROR_PIPE_CONNECTED) return true;
    if (error != ERROR_IO_PENDING) return false;
    DWORD transferred = 0;
    while (keepWaiting()) {
        const DWORD wait = WaitForSingleObject(event.get(), 50);
        if (wait == WAIT_OBJECT_0) return GetOverlappedResult(pipe, &io, &transferred, FALSE) != FALSE;
        if (wait != WAIT_TIMEOUT) break;
    }
    CancelIoEx(pipe, &io);
    GetOverlappedResult(pipe, &io, &transferred, TRUE);
    return false;
}

template<typename Continue>
bool Read(HANDLE pipe, void* buffer, DWORD size, DWORD timeout, Continue keepWaiting)
{
    const UniqueHandle event(CreateEventW(nullptr, TRUE, FALSE, nullptr));
    if (!event) return false;
    const ULONGLONG expires = timeout == INFINITE ? MAXULONGLONG : GetTickCount64() + timeout;
    for (auto* data = static_cast<uint8_t*>(buffer); size;) {
        if (!keepWaiting() || GetTickCount64() >= expires) return false;
        ResetEvent(event.get());
        OVERLAPPED io{};
        io.hEvent = event.get();
        DWORD transferred = 0;
        if (!ReadFile(pipe, data, size, &transferred, &io)) {
            if (GetLastError() != ERROR_IO_PENDING) return false;
            DWORD wait = WAIT_TIMEOUT;
            while (wait == WAIT_TIMEOUT) {
                wait = WaitForSingleObject(event.get(), 50);
                if (wait == WAIT_TIMEOUT && (GetTickCount64() >= expires || !keepWaiting())) {
                    CancelIoEx(pipe, &io);
                    GetOverlappedResult(pipe, &io, &transferred, TRUE);
                    return false;
                }
            }
            if (wait != WAIT_OBJECT_0 || !GetOverlappedResult(pipe, &io, &transferred, FALSE)) return false;
        }
        if (!transferred) return false;
        data += transferred;
        size -= transferred;
    }
    return true;
}

inline bool Read(HANDLE pipe, void* buffer, DWORD size)
{
    return Read(pipe, buffer, size, Timeout, [] { return true; });
}

inline bool Write(HANDLE pipe, const void* buffer, DWORD size)
{
    const UniqueHandle event(CreateEventW(nullptr, TRUE, FALSE, nullptr));
    return event && SUCCEEDED(WritePipe(pipe, event.get(), buffer, size, Timeout));
}

inline bool Frame(HANDLE pipe, uint8_t flags, int64_t pts, const uint8_t* data, uint32_t size)
{
    if (!size || size > MaxPacketPayload) return false;
    std::vector<uint8_t> packet(PacketHeaderSize + size);
    packet[0] = flags;
    WriteBigEndian64(packet.data() + 1, pts);
    WriteBigEndian32(packet.data() + 9, size);
    std::copy_n(data, size, packet.data() + PacketHeaderSize);
    return Write(pipe, packet.data(), static_cast<DWORD>(packet.size()));
}

inline std::vector<uint8_t> TokenValue(HANDLE token, TOKEN_INFORMATION_CLASS field)
{
    DWORD size = 0;
    GetTokenInformation(token, field, nullptr, 0, &size);
    std::vector<uint8_t> data(size);
    if (!size || !GetTokenInformation(token, field, data.data(), size, &size)) data.clear();
    return data;
}

inline std::wstring TokenUserSid(HANDLE token)
{
    const auto user = TokenValue(token, TokenUser);
    LPWSTR text = nullptr;
    if (user.empty() || !ConvertSidToStringSidW(reinterpret_cast<const TOKEN_USER*>(user.data())->User.Sid, &text)) return {};
    const LocalMemory owned(text);
    return text;
}

inline std::wstring ConsoleUserSid(DWORD session)
{
    HANDLE opened = nullptr;
    if (!WTSQueryUserToken(session, &opened)) return {};
    return TokenUserSid(UniqueHandle(opened).get());
}

inline UniqueHandle ClientToken(HANDLE pipe)
{
    if (!ImpersonateNamedPipeClient(pipe)) return {};
    HANDLE opened = nullptr;
    const bool read = OpenThreadToken(GetCurrentThread(), TOKEN_QUERY, TRUE, &opened) != FALSE;
    if (!RevertToSelf()) __fastfail(FAST_FAIL_FATAL_APP_EXIT);
    return UniqueHandle(read ? opened : nullptr);
}

struct Caller {
    DWORD pid = 0, session = 0;
    UniqueHandle process;

    bool Current(DWORD console) const
    {
        return process && console != 0 && console != MAXDWORD && session == console &&
            WaitForSingleObject(process.get(), 0) == WAIT_TIMEOUT;
    }
};

inline Caller Verify(HANDLE pipe, const std::wstring& installed, DWORD console, const std::wstring& consoleUser)
{
    Caller caller;
    if (!GetNamedPipeClientProcessId(pipe, &caller.pid)) return {};
    caller.process.reset(OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | SYNCHRONIZE, FALSE, caller.pid));
    const auto token = ClientToken(pipe);
    if (!caller.process || !token) return {};
    const auto integrity = TokenValue(token.get(), TokenIntegrityLevel);
    const auto container = TokenValue(token.get(), TokenIsAppContainer);
    const auto session = TokenValue(token.get(), TokenSessionId);
    if (integrity.empty() || container.size() != sizeof(DWORD) || session.size() != sizeof(DWORD)) return {};
    const auto* label = reinterpret_cast<const TOKEN_MANDATORY_LABEL*>(integrity.data());
    const auto count = *GetSidSubAuthorityCount(label->Label.Sid);
    if (!count) return {};
    caller.session = *reinterpret_cast<const DWORD*>(session.data());
    const auto rid = *GetSidSubAuthority(label->Label.Sid, count - 1u);
    std::wstring image(32768, L'\0');
    DWORD length = static_cast<DWORD>(image.size());
    if (installed.empty() || !QueryFullProcessImageNameW(caller.process.get(), 0, image.data(), &length) ||
        !CallerAllowed(image.c_str(), installed.c_str(), caller.session, console, rid,
            *reinterpret_cast<const DWORD*>(container.data()) != 0, TokenUserSid(token.get()).c_str(), consoleUser.c_str())) return {};
    return caller.Current(console) ? std::move(caller) : Caller{};
}

}
