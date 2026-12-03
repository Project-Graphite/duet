#include "HostSession.h"
#include "../media/duet_media.h"

#include <dwmapi.h>

#include <algorithm>
#include <cmath>
#include <condition_variable>
#include <deque>
#include <functional>
#include <thread>

using namespace duet;
using namespace duet::host;

namespace {

std::wstring InputDesktopName()
{
    const HDESK desktop = OpenInputDesktop(0, FALSE, DESKTOP_READOBJECTS);
    if (desktop == nullptr) return {};
    wchar_t name[64]{};
    const bool read = GetUserObjectInformationW(desktop, UOI_NAME, name, sizeof name, nullptr);
    CloseDesktop(desktop);
    return read ? name : L"";
}

class FollowedDesktop {
public:
    FollowedDesktop() = default;
    FollowedDesktop(const FollowedDesktop&) = delete;
    FollowedDesktop& operator=(const FollowedDesktop&) = delete;
    ~FollowedDesktop()
    {
        if (current_ != nullptr) CloseDesktop(current_);
    }

    template<typename Before>
    bool Follow(Before beforeSwitch)
    {
        const HDESK next = OpenInputDesktop(0, FALSE, GENERIC_ALL);
        if (next == nullptr) return false;
        wchar_t name[64]{};
        if (!GetUserObjectInformationW(next, UOI_NAME, name, sizeof name, nullptr) || name_ == name) {
            CloseDesktop(next);
            return false;
        }
        beforeSwitch();
        if (!SetThreadDesktop(next)) {
            broken_ = !SameText(name, L"Default");
            CloseDesktop(next);
            return false;
        }
        broken_ = false;
        if (current_ != nullptr) CloseDesktop(current_);
        current_ = next;
        name_ = name;
        return true;
    }

    bool Follow() { return Follow([] {}); }

    const std::wstring& Name() const { return name_; }
    bool Broken() const { return broken_; }

private:
    bool broken_ = false;
    HDESK current_ = nullptr;
    std::wstring name_;
};

struct MonitorBox {
    int left, top, width, height;
};

INPUT MouseEvent(DWORD flags, LONG data = 0)
{
    INPUT input{};
    input.type = INPUT_MOUSE;
    input.mi.dwFlags = flags;
    input.mi.mouseData = static_cast<DWORD>(data);
    return input;
}

INPUT KeyEvent(WORD key, WORD scan, DWORD flags)
{
    INPUT input{};
    input.type = INPUT_KEYBOARD;
    input.ki.wVk = key;
    input.ki.wScan = scan;
    input.ki.dwFlags = flags;
    return input;
}

bool ExtendedKey(uint16_t key)
{
    return key == 0x5B || key == 0x5D || key == 0x90 || (key >= 0x21 && key <= 0x28) || (key >= 0x2C && key <= 0x2E);
}

DWORD ButtonFlags(int button, bool down)
{
    return (down ? 2u : 4u) << (2 * (button - 1));
}

LONG Absolute(double fraction, int start, int length, int origin, int desktopLength)
{
    const double position = (start + std::nearbyint(fraction * (length - 1)) - origin) * 65536.0 / desktopLength;
    return static_cast<LONG>(std::min(65535.0, std::max(0.0, std::ceil(position))));
}

void AddWheel(std::vector<INPUT>& events, DWORD flag, int delta)
{
    const int partial = delta % 120;
    if (delta != partial) events.push_back(MouseEvent(flag, delta - partial));
    if (partial != 0) events.push_back(MouseEvent(flag, partial));
}

bool Deliver(const std::vector<INPUT>& events)
{
    return SendInput(static_cast<UINT>(events.size()), const_cast<INPUT*>(events.data()), sizeof(INPUT)) == events.size();
}

struct Command {
    enum class Kind { Pointer, Key, Text, Release } kind = Kind::Release;
    PointerData pointer{};
    uint16_t codes[5]{};
    size_t count = 0;
    std::wstring text;
};

class InputWorker {
public:
    void Begin(const MonitorBox& monitor, std::function<void()> overflow, std::function<bool()> permitted)
    {
        monitor_ = monitor;
        overflow_ = std::move(overflow);
        permitted_ = std::move(permitted);
        thread_ = std::thread([this] { Run(); });
    }

    void Post(Command command)
    {
        bool full = false;
        {
            std::lock_guard lock(gate_);
            full = queue_.size() >= 1024;
            if (!full) queue_.push_back(std::move(command));
        }
        if (full) overflow_();
        else wake_.notify_one();
    }

    void End()
    {
        {
            std::lock_guard lock(gate_);
            stop_ = true;
        }
        wake_.notify_one();
        if (thread_.joinable()) thread_.join();
    }

private:
    void Run()
    {
        FollowedDesktop desktop;
        desktop.Follow();
        for (;;) {
            Command command;
            bool pending = false;
            {
                std::unique_lock lock(gate_);
                wake_.wait_for(lock, std::chrono::milliseconds(50), [this] { return stop_ || !queue_.empty(); });
                if (stop_) break;
                if (!queue_.empty()) {
                    command = std::move(queue_.front());
                    queue_.pop_front();
                    pending = true;
                }
            }
            if (desktop.Follow()) ReleaseHeld();
            if (pending && (command.kind == Command::Kind::Release || permitted_())) Execute(command);
        }
        ReleaseHeld();
    }

    void Execute(const Command& command)
    {
        switch (command.kind) {
        case Command::Kind::Pointer: Pointer(command.pointer); break;
        case Command::Kind::Key: Chord(command.codes, command.count); break;
        case Command::Kind::Text: Typed(command.text); break;
        case Command::Kind::Release: ReleaseHeld(); break;
        }
    }

    void Pointer(const PointerData& pointer)
    {
        const int width = GetSystemMetrics(SM_CXVIRTUALSCREEN);
        const int height = GetSystemMetrics(SM_CYVIRTUALSCREEN);
        if (width <= 0 || height <= 0) return;
        std::vector<INPUT> events{MouseEvent(MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK)};
        events[0].mi.dx = Absolute(pointer.x, monitor_.left, monitor_.width, GetSystemMetrics(SM_XVIRTUALSCREEN), width);
        events[0].mi.dy = Absolute(pointer.y, monitor_.top, monitor_.height, GetSystemMetrics(SM_YVIRTUALSCREEN), height);
        const bool pressed = pointer.down == 1;
        const bool transition = pointer.down != -1 && held_.Set(pointer.button, pressed);
        if (transition) events.push_back(MouseEvent(ButtonFlags(pointer.button, pressed)));
        AddWheel(events, MOUSEEVENTF_HWHEEL, pointer.dx);
        AddWheel(events, MOUSEEVENTF_WHEEL, -pointer.dy);
        if (!Deliver(events) && transition) held_.Set(pointer.button, !pressed);
    }

    void Chord(const uint16_t* codes, size_t count)
    {
        std::vector<INPUT> downs;
        for (size_t i = 1; i < count; ++i) downs.push_back(KeyEvent(codes[i], 0, ExtendedKey(codes[i]) ? KEYEVENTF_EXTENDEDKEY : 0));
        downs.push_back(KeyEvent(codes[0], 0, ExtendedKey(codes[0]) ? KEYEVENTF_EXTENDEDKEY : 0));
        std::vector<INPUT> ups;
        for (auto key = downs.rbegin(); key != downs.rend(); ++key) {
            ups.push_back(*key);
            ups.back().ki.dwFlags |= KEYEVENTF_KEYUP;
        }
        std::vector<INPUT> events = downs;
        events.insert(events.end(), ups.begin(), ups.end());
        if (!Deliver(events)) Deliver(ups);
    }

    void Typed(const std::wstring& text)
    {
        std::vector<INPUT> events;
        for (const wchar_t character : text) {
            events.push_back(KeyEvent(0, character, KEYEVENTF_UNICODE));
            events.push_back(KeyEvent(0, character, KEYEVENTF_UNICODE | KEYEVENTF_KEYUP));
        }
        std::vector<INPUT> ups;
        for (const wchar_t character : text) ups.push_back(KeyEvent(0, character, KEYEVENTF_UNICODE | KEYEVENTF_KEYUP));
        if (!Deliver(events)) Deliver(ups);
    }

    void ReleaseHeld()
    {
        const unsigned mask = held_.Take();
        std::vector<INPUT> events;
        for (int button = 1; button <= 3; ++button)
            if (mask & (1u << button)) events.push_back(MouseEvent(ButtonFlags(button, false)));
        if (!events.empty()) Deliver(events);
    }

    MonitorBox monitor_{};
    std::function<void()> overflow_;
    std::function<bool()> permitted_;
    HeldButtons held_;
    std::mutex gate_;
    std::condition_variable wake_;
    std::deque<Command> queue_;
    bool stop_ = false;
    std::thread thread_;
};

class Notice {
public:
    void Begin(std::wstring text, std::function<void()> failed)
    {
        text_ = std::move(text);
        failed_ = std::move(failed);
        stop_.reset(CreateEventW(nullptr, TRUE, FALSE, nullptr));
        thread_ = std::thread([this] { Run(); });
    }

    void End()
    {
        if (!thread_.joinable()) return;
        SetEvent(stop_.get());
        thread_.join();
    }

    bool Shows(const std::wstring& desktop)
    {
        std::lock_guard lock(gate_);
        return !shown_.empty() && SameText(shown_.c_str(), desktop.c_str());
    }

private:
    static LRESULT CALLBACK Procedure(HWND window, UINT message, WPARAM wparam, LPARAM lparam)
    {
        switch (message) {
        case WM_ERASEBKGND:
            return 1;
        case WM_NCHITTEST:
            return HTTRANSPARENT;
        case WM_PAINT: {
            PAINTSTRUCT paint;
            const HDC dc = BeginPaint(window, &paint);
            RECT area;
            GetClientRect(window, &area);
            const HBRUSH background = CreateSolidBrush(RGB(28, 28, 32));
            FillRect(dc, &area, background);
            DeleteObject(background);
            const HBRUSH outline = CreateSolidBrush(RGB(96, 96, 104));
            FrameRect(dc, &area, outline);
            DeleteObject(outline);
            const auto* self = reinterpret_cast<Notice*>(GetWindowLongPtrW(window, GWLP_USERDATA));
            const HGDIOBJ previous = SelectObject(dc, self->font_);
            SetBkMode(dc, TRANSPARENT);
            SetTextColor(dc, RGB(240, 240, 244));
            DrawTextW(dc, self->text_.c_str(), -1, &area, DT_CENTER | DT_VCENTER | DT_SINGLELINE);
            SelectObject(dc, previous);
            EndPaint(window, &paint);
            return 0;
        }
        default:
            return DefWindowProcW(window, message, wparam, lparam);
        }
    }

    HWND Create()
    {
        const HDC screen = GetDC(nullptr);
        const HGDIOBJ previous = SelectObject(screen, font_);
        SIZE size{};
        const bool measured = GetTextExtentPoint32W(screen, text_.c_str(), static_cast<int>(text_.size()), &size);
        SelectObject(screen, previous);
        ReleaseDC(nullptr, screen);
        if (!measured) return nullptr;
        const int width = size.cx + 40, height = size.cy + 20;
        const HWND window = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, L"DuetDesktopNotice", text_.c_str(),
            WS_POPUP, (GetSystemMetrics(SM_CXSCREEN) - width) / 2, 12, width, height, nullptr, nullptr, GetModuleHandleW(nullptr), nullptr);
        if (window == nullptr) return nullptr;
        SetWindowLongPtrW(window, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(this));
        ShowWindow(window, SW_SHOWNOACTIVATE);
        UpdateWindow(window);
        return window;
    }

    void Show(const std::wstring& desktop)
    {
        std::lock_guard lock(gate_);
        shown_ = desktop;
    }

    void Run()
    {
        WNDCLASSW windowClass{};
        windowClass.lpfnWndProc = Procedure;
        windowClass.hInstance = GetModuleHandleW(nullptr);
        windowClass.lpszClassName = L"DuetDesktopNotice";
        const bool registered = RegisterClassW(&windowClass) != 0;
        font_ = CreateFontW(-MulDiv(18, static_cast<int>(GetDpiForSystem()), 96), 0, 0, 0, FW_SEMIBOLD, FALSE, FALSE, FALSE, DEFAULT_CHARSET,
            OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Segoe UI");
        FollowedDesktop desktop;
        HWND window = nullptr;
        const auto close = [&] {
            Show({});
            if (window != nullptr) DestroyWindow(window);
            window = nullptr;
        };
        bool broken = !registered || font_ == nullptr;
        while (WaitForSingleObject(stop_.get(), 0) != WAIT_OBJECT_0) {
            if (desktop.Follow(close)) {
                const bool secure = !SameText(desktop.Name().c_str(), L"Default");
                window = secure && !broken ? Create() : nullptr;
                if (secure && window == nullptr) failed_();
                else Show(secure ? desktop.Name() : std::wstring());
            } else if (desktop.Broken()) failed_();
            MSG message;
            while (PeekMessageW(&message, nullptr, 0, 0, PM_REMOVE)) {
                TranslateMessage(&message);
                DispatchMessageW(&message);
            }
            DWORD cloaked = 0;
            if (window != nullptr && !(IsWindow(window) && IsWindowVisible(window) &&
                DwmGetWindowAttribute(window, DWMWA_CLOAKED, &cloaked, sizeof cloaked) == S_OK && cloaked == 0 &&
                SetWindowPos(window, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE))) {
                close();
                failed_();
            }
            const HANDLE stop = stop_.get();
            MsgWaitForMultipleObjects(1, &stop, FALSE, 20, QS_ALLINPUT);
        }
        close();
        if (font_ != nullptr) DeleteObject(font_);
    }

    std::wstring text_;
    std::function<void()> failed_;
    UniqueHandle stop_;
    HFONT font_ = nullptr;
    std::mutex gate_;
    std::wstring shown_;
    std::thread thread_;
};

std::vector<DuetDesktopMonitor>* collecting = nullptr;

void Collect(const DuetDesktopMonitor* monitor)
{
    collecting->push_back(*monitor);
}

class RealDesktop final : public DesktopBackend {
public:
    bool Start(const StartData& start, const std::vector<std::wstring>& monitors, VideoSink& sink) override
    {
        std::vector<DuetDesktopMonitor> attached;
        collecting = &attached;
        const int32_t listed = DuetDesktopMonitors(Collect);
        collecting = nullptr;
        std::vector<DuetDesktopMonitor> chosen;
        for (const auto& wanted : monitors) {
            const auto found = std::find_if(attached.begin(), attached.end(), [&](const DuetDesktopMonitor& monitor) {
                return listed >= 0 && wanted == monitor.device;
            });
            if (found == attached.end()) return false;
            chosen.push_back(*found);
        }
        MonitorBox box{chosen[0].left, chosen[0].top, chosen[0].right, chosen[0].bottom};
        for (const auto& monitor : chosen) {
            box.left = std::min(box.left, monitor.left);
            box.top = std::min(box.top, monitor.top);
            box.width = std::max(box.width, monitor.right);
            box.height = std::max(box.height, monitor.bottom);
        }
        box.width -= box.left;
        box.height -= box.top;

        const auto phone = Printable(start.phone);
        sink_ = &sink;
        active_ = this;
        input_.Begin(box, [this] { sink_->Ended(EndUnavailable); }, [this] { return Permitted(); });
        notice_.Begin((phone.empty() ? L"A phone" : phone) + L" is viewing this PC", [this] { sink_->Ended(EndNoNotice); });
        if (DuetDesktopStart(chosen.data(), static_cast<int32_t>(chosen.size()), start.width, start.height, start.fps, start.bitrate,
            DUET_DESKTOP_SECURE, OnPacket, OnEnded, &capture_) >= 0) return true;
        Stop();
        return false;
    }

    void KeyFrame() override { DuetDesktopKeyFrame(capture_); }
    void LocalCursor(bool local) override { DuetDesktopLocalCursor(capture_, local ? 1 : 0); }

    void Pointer(const PointerData& pointer) override
    {
        Command command;
        command.kind = Command::Kind::Pointer;
        command.pointer = pointer;
        input_.Post(std::move(command));
    }

    void Key(uint16_t key, const uint16_t* modifiers, size_t count) override
    {
        Command command;
        command.kind = Command::Kind::Key;
        command.codes[0] = key;
        std::copy_n(modifiers, count, command.codes + 1);
        command.count = count + 1;
        input_.Post(std::move(command));
    }

    void Text(const wchar_t* text, size_t length) override
    {
        Command command;
        command.kind = Command::Kind::Text;
        command.text.assign(text, length);
        input_.Post(std::move(command));
    }

    void Release() override { input_.Post({}); }

    void Stop() override
    {
        if (capture_ != nullptr) DuetDesktopStop(capture_);
        capture_ = nullptr;
        notice_.End();
        input_.End();
        active_ = nullptr;
    }

private:
    bool Permitted()
    {
        const auto name = InputDesktopName();
        return DesktopAllowed(name.c_str(), notice_.Shows(name));
    }

    static int32_t OnPacket(uint8_t flags, int64_t pts, const uint8_t* data, int32_t size)
    {
        RealDesktop* const desktop = active_;
        if (desktop == nullptr) return 1;
        if (!desktop->Permitted()) {
            desktop->sink_->Withheld();
            return 1;
        }
        return desktop->sink_->Packet(flags, pts, data, size);
    }

    static void OnEnded(int32_t reason, int32_t)
    {
        RealDesktop* const desktop = active_;
        if (desktop != nullptr)
            desktop->sink_->Ended(reason == 1 ? EndMonitorLost : reason == 3 ? EndTimeout : EndUnavailable);
    }

    static inline RealDesktop* active_ = nullptr;
    VideoSink* sink_ = nullptr;
    DuetDesktopCapture* capture_ = nullptr;
    InputWorker input_;
    Notice notice_;
};

}

int wmain(int argc, wchar_t** argv)
{
    if (!SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32 | LOAD_LIBRARY_SEARCH_APPLICATION_DIR)) return 5;
    if (argc != 3 || wcscmp(argv[1], L"--desktop") != 0 || !ValidNonce(argv[2])) return 2;
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    DWORD session = 0;
    if (!ProcessIdToSessionId(GetCurrentProcessId(), &session) || session == 0 || session != WTSGetActiveConsoleSessionId()) return 3;
    const auto sid = ConsoleUserSid(session);
    const auto directory = Directory();
    if (sid.empty() || directory.empty()) return 4;
    const auto duet = directory + L"Duet.exe";
    const UniqueHandle streaming(OpenEventW(EVENT_MODIFY_STATE, FALSE, StreamingName(argv[2]).c_str()));
    if (!streaming) return 5;
    RealDesktop desktop;
    const bool ran = RunDesktopSession({ProductPrefix, session, argv[2], sid}, desktop,
        [&](HANDLE pipe) -> DWORD {
            const auto caller = Verify(pipe, duet, WTSGetActiveConsoleSessionId(), sid);
            return caller.process ? caller.pid : 0;
        },
        [&](bool on) { if (on) SetEvent(streaming.get()); else ResetEvent(streaming.get()); },
        [&] { return WTSGetActiveConsoleSessionId() == session; });
    return ran ? 0 : 1;
}
