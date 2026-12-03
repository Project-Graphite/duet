#include "HostSession.h"

#include <chrono>
#include <cstdarg>
#include <cwctype>
#include <thread>

using namespace duet;
using namespace duet::host;

#define DUET_HOST_TEST extern "C" __declspec(dllexport)

namespace {

constexpr uint8_t Config[] = {0, 0, 0, 1, 0x67, 0x10, 0, 0, 0, 1, 0x68, 0x20};
constexpr uint8_t Idr[] = {0, 0, 0, 1, 0x65, 0x30};
constexpr uint8_t Delta[] = {0, 0, 0, 1, 0x41, 0x40};
constexpr uint8_t CursorShape = 8;
constexpr uint8_t Cursor[] = {0, 1, 0, 1, 0, 0, 0, 0, 10, 20, 30, 255};

std::wstring UserSid()
{
    HANDLE opened = nullptr;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &opened)) return {};
    return TokenUserSid(UniqueHandle(opened).get());
}

class TestHost;

class TestDesktop final : public DesktopBackend {
public:
    explicit TestDesktop(TestHost& host) : host_(host) {}

    bool Start(const StartData& start, const std::vector<std::wstring>& monitors, VideoSink& sink) override;
    void KeyFrame() override;
    void LocalCursor(bool local) override;
    void Pointer(const PointerData& pointer) override;
    void Key(uint16_t key, const uint16_t* modifiers, size_t count) override;
    void Text(const wchar_t* text, size_t length) override;
    void Release() override;
    void Stop() override;
    void SwitchDesktop();

private:
    void Emit(uint8_t flags, const uint8_t* data, int32_t size);

    void Restart()
    {
        pts_ += 33333;
        uint8_t config[sizeof Config];
        std::copy_n(Config, sizeof Config, config);
        config[5] = static_cast<uint8_t>(config[5] + generation_);
        Emit(PacketCodecConfig, config, sizeof config);
        Emit(PacketKeyFrame, Idr, sizeof Idr);
    }

    TestHost& host_;
    std::mutex gate_;
    VideoSink* sink_ = nullptr;
    int64_t pts_ = 0;
    uint8_t generation_ = 0;
    HeldButtons held_;
    std::atomic<bool> done_{false};
    std::thread ticker_;
};

class TestHelper final : public Helper {
public:
    TestHelper(TestHost& host, DWORD session, std::wstring nonce);
    ~TestHelper() override { Terminate(0); }
    DWORD Pid() const override { return GetCurrentProcessId(); }
    bool Alive() override { return !done_; }
    bool Streaming() override { return streaming_; }
    void Terminate(DWORD) override
    {
        stop_ = true;
        if (thread_.joinable()) thread_.join();
    }

private:
    std::atomic<bool> stop_{false}, done_{false}, streaming_{false};
    std::thread thread_;
};

class TestHost final : public ServicePlatform {
public:
    explicit TestHost(std::wstring prefix) : prefix_(std::move(prefix))
    {
        std::wstring path(32768, L'\0');
        path.resize(GetModuleFileNameW(nullptr, path.data(), static_cast<DWORD>(path.size())));
        image_ = path;
        ProcessIdToSessionId(GetCurrentProcessId(), &session_);
        console_ = session_;
        user_ = UserSid();
        pipe_ = Pipe(PipePath(prefix_, L"Host"), ServiceAccess, PIPE_ACCESS_DUPLEX);
        if (pipe_) server_ = std::thread([this] { ServeForever(pipe_.get(), *this, [this] { return stopping_.load(); }); });
    }

    ~TestHost() override
    {
        stopping_ = true;
        if (server_.joinable()) server_.join();
    }

    bool Ready() const { return static_cast<bool>(pipe_); }
    bool Enabled() override { return ServiceMayRun(enabled_, L"Test\\", L"test\\"); }
    DWORD Console() override { return console_; }
    Caller Verify(HANDLE pipe) override { return duet::host::Verify(pipe, image_, Console(), user_); }

    std::unique_ptr<Helper> Launch(const Caller& caller, const std::wstring& nonce) override
    {
        ++launched_;
        return std::make_unique<TestHelper>(*this, caller.session, nonce);
    }

    void SendSas() override { Record(L"sas"); }

    void Record(const std::wstring& line)
    {
        std::lock_guard lock(gate_);
        lines_ += line + L"\n";
    }

    std::wstring Lines()
    {
        std::lock_guard lock(gate_);
        return lines_;
    }

    void Clear()
    {
        std::lock_guard lock(gate_);
        lines_.clear();
        pointers_ = 0;
    }

    int CountPointer() { return ++pointers_; }
    int Pointers() const { return pointers_; }

    void Switch()
    {
        std::lock_guard lock(activeGate_);
        if (active_ != nullptr) active_->SwitchDesktop();
    }

    void Activate(TestDesktop* desktop)
    {
        std::lock_guard lock(activeGate_);
        active_ = desktop;
    }

    void SetDesktop(const wchar_t* name, bool noticeShown)
    {
        std::lock_guard lock(gate_);
        desktopName_ = name;
        noticeShown_ = noticeShown;
    }

    bool Permitted()
    {
        std::lock_guard lock(gate_);
        return DesktopAllowed(desktopName_.c_str(), noticeShown_);
    }

    const std::wstring& Prefix() const { return prefix_; }
    const std::wstring& User() const { return user_; }
    const std::wstring& Image() const { return image_; }
    DWORD Session() const { return session_; }
    bool Stopping() const { return stopping_; }
    std::atomic<bool> enabled_{true};
    std::atomic<DWORD> console_{0};
    std::atomic<int> launched_{0};
    std::atomic<bool> holding_{false};
    std::atomic<int> pointers_{0};

private:
    std::wstring prefix_, image_, user_, lines_, desktopName_ = L"Default";
    bool noticeShown_ = false;
    DWORD session_ = 0;
    UniqueHandle pipe_;
    std::mutex gate_, activeGate_;
    TestDesktop* active_ = nullptr;
    std::atomic<bool> stopping_{false};
    std::thread server_;
};

TestHelper::TestHelper(TestHost& host, DWORD session, std::wstring nonce)
{
    thread_ = std::thread([this, &host, session, nonce = std::move(nonce)] {
        TestDesktop desktop(host);
        RunDesktopSession({host.Prefix(), session, nonce, host.User()}, desktop,
            [&host](HANDLE pipe) -> DWORD {
                const auto caller = duet::host::Verify(pipe, host.Image(), host.console_, host.User());
                return caller.process ? caller.pid : 0;
            },
            [this](bool on) { streaming_ = on; },
            [this, &host, session] { return !stop_ && !host.Stopping() && host.console_ == session; });
        done_ = true;
    });
}

std::wstring Fixed(const wchar_t* format, ...)
{
    wchar_t line[256];
    va_list arguments;
    va_start(arguments, format);
    vswprintf_s(line, format, arguments);
    va_end(arguments);
    return line;
}

void TestDesktop::Emit(uint8_t flags, const uint8_t* data, int32_t size)
{
    if (host_.holding_) sink_->Withheld();
    else sink_->Packet(flags, pts_, data, size);
}

bool TestDesktop::Start(const StartData& start, const std::vector<std::wstring>& monitors, VideoSink& sink)
{
    {
        std::lock_guard lock(gate_);
        sink_ = &sink;
        Restart();
    }
    std::wstring names;
    for (const auto& monitor : monitors) names += (names.empty() ? L"" : L"+") + monitor;
    host_.Record(Fixed(L"start %d %d %d %d %ls %ls", start.width, start.height, start.fps, start.bitrate, names.c_str(), start.phone));
    host_.Activate(this);
    ticker_ = std::thread([this] {
        while (!done_) {
            std::this_thread::sleep_for(std::chrono::milliseconds(33));
            std::lock_guard lock(gate_);
            if (done_) break;
            pts_ += 33333;
            Emit(0, Delta, sizeof Delta);
        }
    });
    return true;
}

void TestDesktop::KeyFrame()
{
    host_.Record(L"keyframe");
    std::lock_guard lock(gate_);
    Restart();
}

void TestDesktop::LocalCursor(bool local)
{
    host_.Record(local ? L"cursor 1" : L"cursor 0");
    if (!local) return;
    std::lock_guard lock(gate_);
    Emit(CursorShape, Cursor, sizeof Cursor);
}

void TestDesktop::Pointer(const PointerData& pointer)
{
    if (!host_.Permitted()) return host_.Record(L"refused pointer");
    if (host_.CountPointer() <= 64) host_.Record(Fixed(L"pointer %.4f %.4f %d %d %d %d", pointer.x, pointer.y, pointer.button, pointer.down, pointer.dx, pointer.dy));
    std::lock_guard lock(gate_);
    if (pointer.down != -1) held_.Set(pointer.button, pointer.down == 1);
}

void TestDesktop::Key(uint16_t key, const uint16_t* modifiers, size_t count)
{
    if (!host_.Permitted()) return host_.Record(L"refused key");
    std::wstring line = Fixed(L"key %u", key);
    for (size_t i = 0; i < count; ++i) line += Fixed(L" %u", modifiers[i]);
    host_.Record(line);
}

void TestDesktop::Text(const wchar_t* text, size_t length)
{
    if (!host_.Permitted()) return host_.Record(L"refused text");
    host_.Record(L"text " + std::wstring(text, length));
}

void TestDesktop::Release()
{
    host_.Record(L"release");
    std::lock_guard lock(gate_);
    held_.Take();
}

void TestDesktop::Stop()
{
    done_ = true;
    if (ticker_.joinable()) ticker_.join();
    host_.Activate(nullptr);
    host_.Record(L"stop");
}

void TestDesktop::SwitchDesktop()
{
    std::lock_guard lock(gate_);
    if (done_) return;
    if (held_.Take()) host_.Record(L"release-on-switch");
    host_.Record(L"switch");
    ++generation_;
    Restart();
}

}

DUET_HOST_TEST void* DuetHostTestStart(const wchar_t* prefix)
{
    if (!prefix || wcsncmp(prefix, TestPrefix, wcslen(TestPrefix)) != 0 || wcslen(prefix) > 120) return nullptr;
    for (const wchar_t* c = prefix; *c; ++c)
        if (!iswalnum(*c) && *c != L'.') return nullptr;
    auto host = std::make_unique<TestHost>(prefix);
    return host->Ready() ? host.release() : nullptr;
}

DUET_HOST_TEST void DuetHostTestStop(void* host) { delete static_cast<TestHost*>(host); }

DUET_HOST_TEST void DuetHostTestSet(void* host, int enabled, uint32_t console)
{
    auto* test = static_cast<TestHost*>(host);
    test->enabled_ = enabled != 0;
    test->console_ = console == 0 ? test->Session() : console;
}

DUET_HOST_TEST void DuetHostTestDesktop(void* host, const wchar_t* name, int noticeShown)
{
    static_cast<TestHost*>(host)->SetDesktop(name, noticeShown != 0);
}

DUET_HOST_TEST void DuetHostTestHold(void* host, int holding) { static_cast<TestHost*>(host)->holding_ = holding != 0; }

DUET_HOST_TEST void DuetHostTestSwitch(void* host) { static_cast<TestHost*>(host)->Switch(); }

DUET_HOST_TEST void DuetHostTestClear(void* host) { static_cast<TestHost*>(host)->Clear(); }

DUET_HOST_TEST int DuetHostTestPointers(void* host) { return static_cast<TestHost*>(host)->Pointers(); }

DUET_HOST_TEST int DuetHostTestLaunched(void* host) { return static_cast<TestHost*>(host)->launched_; }

DUET_HOST_TEST int DuetHostTestRecord(void* host, wchar_t* buffer, int capacity)
{
    const auto lines = static_cast<TestHost*>(host)->Lines();
    if (capacity > 0) {
        const auto copied = (std::min)(lines.size(), static_cast<size_t>(capacity - 1));
        std::copy_n(lines.data(), copied, buffer);
        buffer[copied] = L'\0';
    }
    return static_cast<int>(lines.size());
}

DUET_HOST_TEST int DuetHostCallerAllowed(const wchar_t* image, const wchar_t* installed, uint32_t session, uint32_t console,
    uint32_t integrity, int appContainer, const wchar_t* userSid, const wchar_t* consoleUserSid)
{
    return CallerAllowed(image, installed, session, console, integrity, appContainer != 0, userSid, consoleUserSid);
}

DUET_HOST_TEST int DuetHostDesktopAllowed(const wchar_t* inputDesktop, int noticeShown)
{
    return DesktopAllowed(inputDesktop, noticeShown != 0);
}

DUET_HOST_TEST int DuetHostPrintable(const wchar_t* text, wchar_t* buffer, int capacity)
{
    const auto printable = Printable(text);
    const auto copied = (std::min)(printable.size(), static_cast<size_t>(capacity - 1));
    std::copy_n(printable.data(), copied, buffer);
    buffer[copied] = L'\0';
    return static_cast<int>(printable.size());
}

DUET_HOST_TEST int DuetHostSasMarkersClear(int touch, int restoreWritten)
{
    return SasMarkersClear({touch != 0, std::nullopt}, restoreWritten != 0);
}

DUET_HOST_TEST int DuetHostServiceMayRun(int enabled, const wchar_t* directory, const wchar_t* installedDirectory)
{
    return ServiceMayRun(enabled != 0, directory, installedDirectory);
}

DUET_HOST_TEST int DuetHostSasAllowed(int viewing, uint64_t now, uint64_t last) { return SasAllowed(viewing != 0, now, last); }

DUET_HOST_TEST int DuetHostValidNonce(const wchar_t* nonce) { return ValidNonce(nonce); }

DUET_HOST_TEST int DuetHostValidStart(int32_t width, int32_t height, int32_t fps, int32_t bitrate)
{
    return ValidStart(width, height, fps, bitrate);
}

DUET_HOST_TEST int DuetHostValidPointer(double x, double y, int32_t button, int32_t down, int32_t dx, int32_t dy)
{
    return ValidPointer(x, y, button, down, dx, dy);
}

DUET_HOST_TEST int DuetHostValidKey(uint16_t key, const uint16_t* modifiers, int count)
{
    return ValidKey(key, modifiers, static_cast<size_t>(count));
}

DUET_HOST_TEST int DuetHostValidText(const wchar_t* text, int length)
{
    return ValidText(text, static_cast<size_t>(length));
}

DUET_HOST_TEST int64_t DuetHostSasToSet(int hasCurrent, uint32_t current)
{
    const auto set = SasToSet(hasCurrent ? std::optional<DWORD>(current) : std::nullopt);
    return set ? static_cast<int64_t>(*set) : -1;
}

DUET_HOST_TEST int64_t DuetHostSasRestore(int hasCurrent, uint32_t current, int hasSet, uint32_t set, int hasPrevious, uint32_t previous)
{
    const auto restore = SasRestoreFor(hasCurrent ? std::optional<DWORD>(current) : std::nullopt,
        hasSet ? std::optional<DWORD>(set) : std::nullopt, hasPrevious ? std::optional<DWORD>(previous) : std::nullopt);
    return !restore.touch ? -2 : restore.value ? static_cast<int64_t>(*restore.value) : -1;
}
