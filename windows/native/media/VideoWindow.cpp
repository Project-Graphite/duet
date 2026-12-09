#include "Support.h"
#include "Mp4Recorder.h"
#include "..\shared\H264Decoder.h"

#include <d3d11_4.h>
#include <dwmapi.h>
#include <dxgi1_6.h>
#include <shellapi.h>
#include <windowsx.h>
#include <wrl/client.h>

#include <array>
#include <cstring>
#include <deque>
#include <mutex>
#include <optional>
#include <string>
#include <thread>
#include <vector>

using Microsoft::WRL::ComPtr;

namespace {

constexpr wchar_t WindowClass[] = L"ProjectGraphite.Duet.Video";
constexpr UINT DestroyMessage = WM_APP + 1;
constexpr UINT KeyFrameMessage = WM_APP + 2;
constexpr UINT TitleMessage = WM_APP + 3;
constexpr UINT CommandMessage = WM_APP + 4;
constexpr UINT_PTR SizingTimer = 1;
constexpr UINT_PTR FlashTimer = 2;
constexpr ULONGLONG FlashMilliseconds = 260;
constexpr size_t MaxQueuedPackets = 60;
constexpr size_t MaxQueuedBytes = 16 * 1024 * 1024;
constexpr DWORD WindowStyle = WS_OVERLAPPEDWINDOW;
constexpr float Backdrop[4] = {0.07f, 0.07f, 0.08f, 1.0f};

struct Packet {
    uint8_t flags;
    int64_t pts;
    std::vector<uint8_t> payload;
    LONGLONG pushed;
};

struct Presented {
    UINT count;
    LONGLONG pushed;
};

enum class CommandKind { Snapshot, StartRecording, StopRecording };

struct Command {
    CommandKind kind;
    const wchar_t* path;
    uint32_t* width;
    uint32_t* height;
    uint8_t** pixels;
    HRESULT result;
};

struct Graphics {
    ComPtr<ID3D11Device> device;
    ComPtr<ID3D11DeviceContext> deviceContext;
    ComPtr<ID3D11VideoDevice> videoDevice;
    ComPtr<ID3D11VideoContext> videoContext;
    ComPtr<IMFDXGIDeviceManager> deviceManager;
    ComPtr<IDXGISwapChain1> swapChain;
    ComPtr<ID3D11VideoProcessorEnumerator> enumerator;
    ComPtr<ID3D11VideoProcessor> processor;
    UINT processorWidth = 0;
    UINT processorHeight = 0;
    duet::H264Decoder decoder;
    ComPtr<IMFSample> lastFrame;
};
struct IconDestroyer {
    void operator()(HICON icon) const noexcept { DestroyIcon(icon); }
};
using UniqueIcon = std::unique_ptr<std::remove_pointer_t<HICON>, IconDestroyer>;

RECT Fit(LONG targetWidth, LONG targetHeight, LONG width, LONG height)
{
    if (static_cast<LONGLONG>(targetWidth) * height > static_cast<LONGLONG>(targetHeight) * width) {
        const LONG fitted = MulDiv(targetHeight, width, height);
        const LONG left = (targetWidth - fitted) / 2;
        return {left, 0, left + fitted, targetHeight};
    }
    const LONG fitted = MulDiv(targetWidth, height, width);
    const LONG top = (targetHeight - fitted) / 2;
    return {0, top, targetWidth, top + fitted};
}

SIZE Shrink(SIZE size, SIZE bounds)
{
    if (size.cx <= bounds.cx && size.cy <= bounds.cy) {
        return size;
    }
    const RECT fitted = Fit(bounds.cx, bounds.cy, size.cx, size.cy);
    return {fitted.right - fitted.left, fitted.bottom - fitted.top};
}

uint32_t Modifiers()
{
    return (GetKeyState(VK_SHIFT) < 0 ? DUET_MODIFIER_SHIFT : 0) | (GetKeyState(VK_CONTROL) < 0 ? DUET_MODIFIER_CONTROL : 0) |
        (GetKeyState(VK_MENU) < 0 ? DUET_MODIFIER_ALT : 0);
}

int32_t Button(UINT message)
{
    switch (message) {
    case WM_LBUTTONDOWN:
    case WM_LBUTTONUP:
    case WM_LBUTTONDBLCLK:
        return DUET_POINTER_LEFT;
    case WM_RBUTTONDOWN:
    case WM_RBUTTONUP:
    case WM_RBUTTONDBLCLK:
        return DUET_POINTER_RIGHT;
    default:
        return DUET_POINTER_MIDDLE;
    }
}

MONITORINFO Monitor(HMONITOR monitor)
{
    MONITORINFO info{sizeof info};
    GetMonitorInfoW(monitor, &info);
    return info;
}

}

struct DuetVideo {
    DuetVideo(uint32_t flags, DuetVideoCallback callback, void* context) : flags_(flags), callback_(callback), context_(context) {}

    HRESULT Create(const wchar_t* title, int32_t width, int32_t height)
    {
        if (width <= 0 || height <= 0) {
            return E_INVALIDARG;
        }
        picture_ = {width, height};
        ready_.reset(CreateEventW(nullptr, TRUE, FALSE, nullptr));
        packetEvent_.reset(CreateEventW(nullptr, FALSE, FALSE, nullptr));
        if (!ready_ || !packetEvent_) {
            return duet::LastError();
        }
        thread_ = std::thread(&DuetVideo::Run, this, std::wstring(title));
        WaitForSingleObject(ready_.get(), INFINITE);
        if (FAILED(startResult_)) {
            thread_.join();
        }
        return startResult_;
    }

    HRESULT Push(uint8_t flags, int64_t ptsMicroseconds, const uint8_t* data, uint32_t size)
    {
        if (size > duet::MaxPacketPayload) {
            return E_INVALIDARG;
        }
        Packet packet{flags, ptsMicroseconds, std::vector<uint8_t>(data, data + size), duet::Now()};
        {
            std::lock_guard lock(mutex_);
            RETURN_IF_FAILED(renderResult_);
            if (queue_.size() >= MaxQueuedPackets || queuedBytes_ + size > MaxQueuedBytes) {
                const auto newestConfig =
                    std::find_if(queue_.rbegin(), queue_.rend(), [](const Packet& queued) { return (queued.flags & duet::PacketCodecConfig) != 0; });
                std::deque<Packet> kept;
                if (newestConfig != queue_.rend()) {
                    kept.push_back(std::move(*newestConfig));
                }
                latency_.Drop(queue_.size() - kept.size());
                queue_.swap(kept);
                queuedBytes_ = queue_.empty() ? 0 : queue_.front().payload.size();
                skipUntilKeyFrame_ = true;
                PostMessageW(window_, KeyFrameMessage, 0, 0);
            }
            if (skipUntilKeyFrame_ && (flags & (duet::PacketCodecConfig | duet::PacketKeyFrame)) == 0) {
                latency_.Drop(1);
                return S_FALSE;
            }
            if (flags & duet::PacketKeyFrame) {
                skipUntilKeyFrame_ = false;
            }
            queuedBytes_ += size;
            queue_.push_back(std::move(packet));
        }
        return SetEvent(packetEvent_.get()) ? S_OK : duet::LastError();
    }

    HRESULT SetTitle(const wchar_t* title)
    {
        {
            std::lock_guard lock(mutex_);
            pendingTitle_ = title;
        }
        return PostMessageW(window_, TitleMessage, 0, 0) ? S_OK : duet::LastError();
    }

    HWND Window() const noexcept { return window_; }

    DuetLatency Latency()
    {
        std::lock_guard lock(mutex_);
        return latency_.Snapshot();
    }

    HRESULT Snapshot(uint32_t* width, uint32_t* height, uint8_t** pixels)
    {
        Command command{CommandKind::Snapshot, nullptr, width, height, pixels, HRESULT_FROM_WIN32(ERROR_INVALID_WINDOW_HANDLE)};
        SendMessageW(window_, CommandMessage, 0, reinterpret_cast<LPARAM>(&command));
        return command.result;
    }

    HRESULT Record(const wchar_t* path)
    {
        Command command{path != nullptr ? CommandKind::StartRecording : CommandKind::StopRecording, path, nullptr, nullptr, nullptr,
            HRESULT_FROM_WIN32(ERROR_INVALID_WINDOW_HANDLE)};
        SendMessageW(window_, CommandMessage, 0, reinterpret_cast<LPARAM>(&command));
        return command.result;
    }

    void Destroy()
    {
        PostMessageW(window_, DestroyMessage, 0, 0);
        thread_.join();
    }

private:
    void Run(std::wstring title)
    {
        duet::ComScope com;
        duet::MediaFoundationScope mediaFoundation;
        SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        startResult_ = com.Enter(COINIT_APARTMENTTHREADED);
        if (SUCCEEDED(startResult_)) {
            startResult_ = mediaFoundation.Enter();
        }
        if (SUCCEEDED(startResult_)) {
            startResult_ = duet::Guard([&] { return Initialize(title.c_str()); });
        }
        const bool started = SUCCEEDED(startResult_);
        SetEvent(ready_.get());
        if (!started && window_ != nullptr) {
            DestroyWindow(window_);
        }
        const HANDLE packets = packetEvent_.get();
        for (bool running = started; running;) {
            if (MsgWaitForMultipleObjectsEx(1, &packets, INFINITE, QS_ALLINPUT, MWMO_INPUTAVAILABLE) == WAIT_OBJECT_0) {
                Recover(duet::Guard([&] { return Drain(); }));
            }
            MSG message;
            while (running && PeekMessageW(&message, nullptr, 0, 0, PM_REMOVE)) {
                running = message.message != WM_QUIT;
                TranslateMessage(&message);
                DispatchMessageW(&message);
            }
        }
        FinishRecording();
        graphics_.reset();
    }

    HRESULT Initialize(const wchar_t* title)
    {
        const HINSTANCE instance = GetModuleHandleW(nullptr);
        WNDCLASSEXW windowClass{sizeof windowClass};
        windowClass.style = CS_DBLCLKS;
        windowClass.lpfnWndProc = &DuetVideo::WindowProcedure;
        windowClass.hInstance = instance;
        windowClass.hCursor = LoadCursorW(nullptr, IDC_ARROW);
        windowClass.lpszClassName = WindowClass;
        if (!RegisterClassExW(&windowClass) && GetLastError() != ERROR_CLASS_ALREADY_EXISTS) {
            return duet::LastError();
        }
        POINT cursor{};
        GetCursorPos(&cursor);
        const RECT work = Monitor(MonitorFromPoint(cursor, MONITOR_DEFAULTTOPRIMARY)).rcWork;
        const DWORD extendedStyle = (flags_ & DUET_VIDEO_HIDDEN) != 0 ? WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE : 0;
        if (!CreateWindowExW(extendedStyle, WindowClass, title, WindowStyle, work.left, work.top, 320, 240, nullptr, nullptr, instance, this)) {
            return duet::LastError();
        }
        const BOOL dark = TRUE;
        DwmSetWindowAttribute(window_, DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, sizeof dark);
        wchar_t path[MAX_PATH];
        HICON bigIcon = nullptr;
        HICON littleIcon = nullptr;
        if (GetModuleFileNameW(nullptr, path, ARRAYSIZE(path)) != 0 && ExtractIconExW(path, 0, &bigIcon, &littleIcon, 1) > 0) {
            largeIcon_.reset(bigIcon);
            smallIcon_.reset(littleIcon);
            SendMessageW(window_, WM_SETICON, ICON_BIG, reinterpret_cast<LPARAM>(bigIcon));
            SendMessageW(window_, WM_SETICON, ICON_SMALL, reinterpret_cast<LPARAM>(littleIcon));
        }
        Place(picture_, {(work.left + work.right) / 2, (work.top + work.bottom) / 2});
        RETURN_IF_FAILED(CreateGraphics());
        if ((flags_ & DUET_VIDEO_HIDDEN) == 0) {
            ShowWindow(window_, (flags_ & DUET_VIDEO_SHOW_INACTIVE) != 0 ? SW_SHOWNOACTIVATE : SW_SHOWNORMAL);
        }
        return Paint();
    }

    HRESULT CreateGraphics()
    {
        graphics_.reset();
        graphics_ = std::make_unique<Graphics>();
        ComPtr<ID3D11DeviceContext> context;
        RETURN_IF_FAILED(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, D3D11_CREATE_DEVICE_VIDEO_SUPPORT | D3D11_CREATE_DEVICE_BGRA_SUPPORT,
            nullptr, 0, D3D11_SDK_VERSION, &graphics_->device, nullptr, &context));
        ComPtr<ID3D10Multithread> multithread;
        RETURN_IF_FAILED(graphics_->device.As(&multithread));
        multithread->SetMultithreadProtected(TRUE);
        RETURN_IF_FAILED(graphics_->device.As(&graphics_->videoDevice));
        RETURN_IF_FAILED(context.As(&graphics_->videoContext));
        graphics_->deviceContext = context;
        UINT token = 0;
        RETURN_IF_FAILED(MFCreateDXGIDeviceManager(&token, &graphics_->deviceManager));
        RETURN_IF_FAILED(graphics_->deviceManager->ResetDevice(graphics_->device.Get(), token));
        RETURN_IF_FAILED(graphics_->decoder.Initialize(graphics_->deviceManager.Get()));
        if (!codecConfig_.empty()) {
            ComPtr<IMFSample> unused;
            RETURN_IF_FAILED(graphics_->decoder.Decode(duet::PacketCodecConfig, 0, codecConfig_.data(), static_cast<uint32_t>(codecConfig_.size()), unused));
        }
        ComPtr<IDXGIDevice1> dxgiDevice;
        RETURN_IF_FAILED(graphics_->device.As(&dxgiDevice));
        RETURN_IF_FAILED(dxgiDevice->SetMaximumFrameLatency(1));
        ComPtr<IDXGIAdapter> adapter;
        RETURN_IF_FAILED(dxgiDevice->GetAdapter(&adapter));
        ComPtr<IDXGIFactory2> factory;
        RETURN_IF_FAILED(adapter->GetParent(IID_PPV_ARGS(&factory)));
        DXGI_SWAP_CHAIN_DESC1 description{};
        description.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
        description.SampleDesc.Count = 1;
        description.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
        description.BufferCount = 2;
        description.SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD;
        RETURN_IF_FAILED(factory->CreateSwapChainForHwnd(graphics_->device.Get(), window_, &description, nullptr, nullptr, &graphics_->swapChain));
        return factory->MakeWindowAssociation(window_, DXGI_MWA_NO_ALT_ENTER);
    }

    void RequestKeyFrame()
    {
        if (GetTickCount64() - lastKeyFrameRequest_ >= 1000) {
            lastKeyFrameRequest_ = GetTickCount64();
            Raise(DUET_VIDEO_KEY_FRAME_NEEDED, 0, 0, 0);
        }
    }

    void Recover(HRESULT failure)
    {
        if (SUCCEEDED(failure)) {
            return;
        }
        HRESULT result = failure;
        if (GetTickCount64() - lastRebuild_ >= 2000) {
            lastRebuild_ = GetTickCount64();
            result = duet::Guard([&] { return CreateGraphics(); });
            if (SUCCEEDED(result)) {
                result = Paint();
            }
            if (SUCCEEDED(result)) {
                {
                    std::lock_guard lock(mutex_);
                    skipUntilKeyFrame_ = true;
                }
                lastKeyFrameRequest_ = 0;
                RequestKeyFrame();
                return;
            }
        }
        std::lock_guard lock(mutex_);
        renderResult_ = result;
    }

    SIZE FrameSize() const
    {
        RECT frame{};
        AdjustWindowRectExForDpi(&frame, static_cast<DWORD>(GetWindowLongPtrW(window_, GWL_STYLE)), FALSE,
            static_cast<DWORD>(GetWindowLongPtrW(window_, GWL_EXSTYLE)), GetDpiForWindow(window_));
        return {frame.right - frame.left, frame.bottom - frame.top};
    }

    void Place(SIZE client, POINT centre)
    {
        const RECT work = Monitor(MonitorFromPoint(centre, MONITOR_DEFAULTTONEAREST)).rcWork;
        const SIZE frame = FrameSize();
        const SIZE fitted = Shrink(client, {work.right - work.left - frame.cx, work.bottom - work.top - frame.cy});
        const LONG width = fitted.cx + frame.cx;
        const LONG height = fitted.cy + frame.cy;
        const LONG left = (std::clamp)(centre.x - width / 2, work.left, (std::max)(work.left, work.right - width));
        const LONG top = (std::clamp)(centre.y - height / 2, work.top, (std::max)(work.top, work.bottom - height));
        SetWindowPos(window_, nullptr, left, top, width, height, SWP_NOZORDER | SWP_NOACTIVATE);
    }

    void Follow(SIZE picture)
    {
        picture_ = picture;
        if (fullScreen_ || IsZoomed(window_) || IsIconic(window_)) {
            return;
        }
        RECT client{};
        GetClientRect(window_, &client);
        const LONG longest = (std::max)(client.right, client.bottom);
        const SIZE kept = picture.cx >= picture.cy ? SIZE{longest, MulDiv(longest, picture.cy, picture.cx)} : SIZE{MulDiv(longest, picture.cx, picture.cy), longest};
        RECT window{};
        GetWindowRect(window_, &window);
        Place(Shrink(kept, picture), {(window.left + window.right) / 2, (window.top + window.bottom) / 2});
    }

    void ToggleFullScreen()
    {
        const LONG_PTR style = GetWindowLongPtrW(window_, GWL_STYLE);
        if (!fullScreen_) {
            placement_.length = sizeof placement_;
            GetWindowPlacement(window_, &placement_);
            const RECT screen = Monitor(MonitorFromWindow(window_, MONITOR_DEFAULTTONEAREST)).rcMonitor;
            SetWindowLongPtrW(window_, GWL_STYLE, (style & ~static_cast<LONG_PTR>(WindowStyle)) | WS_POPUP);
            SetWindowPos(window_, HWND_TOP, screen.left, screen.top, screen.right - screen.left, screen.bottom - screen.top,
                SWP_FRAMECHANGED | SWP_NOOWNERZORDER | SWP_NOACTIVATE);
        } else {
            SetWindowLongPtrW(window_, GWL_STYLE, (style & ~static_cast<LONG_PTR>(WS_POPUP)) | WindowStyle);
            if (IsWindowVisible(window_)) {
                SetWindowPlacement(window_, &placement_);
                SetWindowPos(window_, nullptr, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOOWNERZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
            } else {
                const RECT& normal = placement_.rcNormalPosition;
                SetWindowPos(window_, nullptr, normal.left, normal.top, normal.right - normal.left, normal.bottom - normal.top,
                    SWP_NOZORDER | SWP_NOOWNERZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
            }
        }
        fullScreen_ = !fullScreen_;
    }

    HRESULT Drain()
    {
        std::deque<Packet> packets;
        {
            std::lock_guard lock(mutex_);
            packets.swap(queue_);
            queuedBytes_ = 0;
            if (FAILED(renderResult_)) {
                return S_OK;
            }
        }
        ComPtr<IMFSample> latest;
        LONGLONG pushed = 0;
        for (const Packet& packet : packets) {
            ComPtr<IMFSample> frame;
            const HRESULT decoded = graphics_->decoder.Decode(packet.flags, packet.pts, packet.payload.data(), static_cast<uint32_t>(packet.payload.size()), frame);
            if (FAILED(decoded)) {
                RETURN_IF_FAILED(graphics_->device->GetDeviceRemovedReason());
            } else if (packet.flags & duet::PacketCodecConfig) {
                codecConfig_ = packet.payload;
            }
            if (graphics_->decoder.WaitingForKeyFrame() && (packet.flags & duet::PacketCodecConfig) == 0) {
                RequestKeyFrame();
            }
            if (SUCCEEDED(decoded) && frame) {
                latest = frame;
                pushed = packet.pushed;
            }
            RecordPacket(packet);
        }
        if (!latest) {
            return S_OK;
        }
        graphics_->lastFrame = latest;
        const duet::VideoGeometry& geometry = graphics_->decoder.Geometry();
        const SIZE picture{static_cast<LONG>(geometry.width), static_cast<LONG>(geometry.height)};
        if (picture.cx != picture_.cx || picture.cy != picture_.cy) {
            Follow(picture);
        }
        if (graphics_->lastFrame != latest) {
            return S_OK;
        }
        RETURN_IF_FAILED(Render());
        if (!IsWindowVisible(window_)) {
            std::lock_guard lock(mutex_);
            latency_.Record(duet::Milliseconds(duet::Now() - pushed));
            return S_OK;
        }
        UINT presentCount = 0;
        if (FAILED(graphics_->swapChain->GetLastPresentCount(&presentCount))) {
            return S_OK;
        }
        presented_[presentCount % presented_.size()] = {presentCount, pushed};
        DXGI_FRAME_STATISTICS statistics{};
        if (FAILED(graphics_->swapChain->GetFrameStatistics(&statistics))) {
            return S_OK;
        }
        Presented& shown = presented_[statistics.PresentCount % presented_.size()];
        if (shown.count == statistics.PresentCount && shown.pushed != 0) {
            std::lock_guard lock(mutex_);
            latency_.Record(duet::Milliseconds(statistics.SyncQPCTime.QuadPart - shown.pushed));
            shown.pushed = 0;
        }
        return S_OK;
    }

    HRESULT Paint()
    {
        if (graphics_->lastFrame) {
            return Render();
        }
        ComPtr<ID3D11Texture2D> target;
        RETURN_IF_FAILED(graphics_->swapChain->GetBuffer(0, IID_PPV_ARGS(&target)));
        ComPtr<ID3D11RenderTargetView> view;
        RETURN_IF_FAILED(graphics_->device->CreateRenderTargetView(target.Get(), nullptr, &view));
        graphics_->deviceContext->ClearRenderTargetView(view.Get(), Backdrop);
        return graphics_->swapChain->Present(0, 0);
    }

    HRESULT Render()
    {
        const duet::VideoGeometry& geometry = graphics_->decoder.Geometry();
        ComPtr<ID3D11Texture2D> target;
        RETURN_IF_FAILED(graphics_->swapChain->GetBuffer(0, IID_PPV_ARGS(&target)));
        D3D11_TEXTURE2D_DESC targetDescription{};
        target->GetDesc(&targetDescription);
        videoRect_ = Fit(static_cast<LONG>(targetDescription.Width), static_cast<LONG>(targetDescription.Height), static_cast<LONG>(geometry.width), static_cast<LONG>(geometry.height));
        RETURN_IF_FAILED(Blt(target.Get(), videoRect_, FlashStrength()));
        return graphics_->swapChain->Present(0, 0);
    }

    float FlashStrength() const
    {
        const ULONGLONG elapsed = GetTickCount64() - flashStart_;
        if (flashStart_ == 0 || elapsed >= FlashMilliseconds) {
            return 0.0f;
        }
        const float remaining = 1.0f - static_cast<float>(elapsed) / FlashMilliseconds;
        return 0.6f * remaining * remaining;
    }

    void Flash()
    {
        BOOL animated = TRUE;
        if (!SystemParametersInfoW(SPI_GETCLIENTAREAANIMATION, 0, &animated, 0) || !animated) {
            return;
        }
        flashStart_ = GetTickCount64();
        SetTimer(window_, FlashTimer, USER_TIMER_MINIMUM, nullptr);
    }

    HRESULT Blt(ID3D11Texture2D* target, const RECT& destination, float whiten = 0.0f)
    {
        const duet::VideoGeometry& geometry = graphics_->decoder.Geometry();
        ComPtr<IMFMediaBuffer> buffer;
        RETURN_IF_FAILED(graphics_->lastFrame->GetBufferByIndex(0, &buffer));
        ComPtr<IMFDXGIBuffer> surface;
        RETURN_IF_FAILED(buffer.As(&surface));
        ComPtr<ID3D11Texture2D> texture;
        RETURN_IF_FAILED(surface->GetResource(IID_PPV_ARGS(&texture)));
        UINT slice = 0;
        RETURN_IF_FAILED(surface->GetSubresourceIndex(&slice));
        if (!graphics_->processor || graphics_->processorWidth != geometry.width || graphics_->processorHeight != geometry.height) {
            const D3D11_VIDEO_PROCESSOR_CONTENT_DESC content{D3D11_VIDEO_FRAME_FORMAT_PROGRESSIVE, {60, 1}, geometry.width, geometry.height, {60, 1},
                geometry.width, geometry.height, D3D11_VIDEO_USAGE_OPTIMAL_SPEED};
            RETURN_IF_FAILED(graphics_->videoDevice->CreateVideoProcessorEnumerator(&content, &graphics_->enumerator));
            RETURN_IF_FAILED(graphics_->videoDevice->CreateVideoProcessor(graphics_->enumerator.Get(), 0, &graphics_->processor));
            graphics_->videoContext->VideoProcessorSetStreamAutoProcessingMode(graphics_->processor.Get(), 0, FALSE);
            graphics_->videoContext->VideoProcessorSetStreamFrameFormat(graphics_->processor.Get(), 0, D3D11_VIDEO_FRAME_FORMAT_PROGRESSIVE);
            graphics_->processorWidth = geometry.width;
            graphics_->processorHeight = geometry.height;
        }
        const D3D11_VIDEO_COLOR background = whiten > 0 ? D3D11_VIDEO_COLOR{{1.0f, 1.0f, 1.0f, 1.0f}} : D3D11_VIDEO_COLOR{{Backdrop[0], Backdrop[1], Backdrop[2], Backdrop[3]}};
        graphics_->videoContext->VideoProcessorSetOutputBackgroundColor(graphics_->processor.Get(), FALSE, &background);
        graphics_->videoContext->VideoProcessorSetStreamAlpha(graphics_->processor.Get(), 0, TRUE, 1.0f - whiten);
        D3D11_VIDEO_PROCESSOR_COLOR_SPACE input{};
        input.YCbCr_Matrix = geometry.matrix == MFVideoTransferMatrix_BT601 ? 0 : 1;
        input.Nominal_Range = geometry.fullRange ? D3D11_VIDEO_PROCESSOR_NOMINAL_RANGE_0_255 : D3D11_VIDEO_PROCESSOR_NOMINAL_RANGE_16_235;
        graphics_->videoContext->VideoProcessorSetStreamColorSpace(graphics_->processor.Get(), 0, &input);
        D3D11_VIDEO_PROCESSOR_COLOR_SPACE output{};
        output.Nominal_Range = D3D11_VIDEO_PROCESSOR_NOMINAL_RANGE_0_255;
        graphics_->videoContext->VideoProcessorSetOutputColorSpace(graphics_->processor.Get(), &output);

        D3D11_VIDEO_PROCESSOR_INPUT_VIEW_DESC inputDescription{};
        inputDescription.ViewDimension = D3D11_VPIV_DIMENSION_TEXTURE2D;
        inputDescription.Texture2D.ArraySlice = slice;
        ComPtr<ID3D11VideoProcessorInputView> inputView;
        RETURN_IF_FAILED(graphics_->videoDevice->CreateVideoProcessorInputView(texture.Get(), graphics_->enumerator.Get(), &inputDescription, &inputView));
        D3D11_VIDEO_PROCESSOR_OUTPUT_VIEW_DESC outputDescription{D3D11_VPOV_DIMENSION_TEXTURE2D};
        ComPtr<ID3D11VideoProcessorOutputView> outputView;
        RETURN_IF_FAILED(graphics_->videoDevice->CreateVideoProcessorOutputView(target, graphics_->enumerator.Get(), &outputDescription, &outputView));

        const RECT source{0, 0, static_cast<LONG>(geometry.width), static_cast<LONG>(geometry.height)};
        graphics_->videoContext->VideoProcessorSetStreamSourceRect(graphics_->processor.Get(), 0, TRUE, &source);
        graphics_->videoContext->VideoProcessorSetStreamDestRect(graphics_->processor.Get(), 0, TRUE, &destination);
        D3D11_VIDEO_PROCESSOR_STREAM stream{};
        stream.Enable = TRUE;
        stream.pInputSurface = inputView.Get();
        return graphics_->videoContext->VideoProcessorBlt(graphics_->processor.Get(), outputView.Get(), 0, 1, &stream);
    }

    HRESULT TakeSnapshot(const Command& command)
    {
        if (!graphics_ || !graphics_->lastFrame) {
            return HRESULT_FROM_WIN32(ERROR_NO_DATA);
        }
        const duet::VideoGeometry geometry = graphics_->decoder.Geometry();
        D3D11_TEXTURE2D_DESC description{};
        description.Width = geometry.width;
        description.Height = geometry.height;
        description.MipLevels = 1;
        description.ArraySize = 1;
        description.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
        description.SampleDesc.Count = 1;
        description.Usage = D3D11_USAGE_DEFAULT;
        description.BindFlags = D3D11_BIND_RENDER_TARGET;
        ComPtr<ID3D11Texture2D> target;
        RETURN_IF_FAILED(graphics_->device->CreateTexture2D(&description, nullptr, &target));
        const RECT whole{0, 0, static_cast<LONG>(geometry.width), static_cast<LONG>(geometry.height)};
        RETURN_IF_FAILED(Blt(target.Get(), whole));
        description.Usage = D3D11_USAGE_STAGING;
        description.BindFlags = 0;
        description.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        ComPtr<ID3D11Texture2D> staging;
        RETURN_IF_FAILED(graphics_->device->CreateTexture2D(&description, nullptr, &staging));
        graphics_->deviceContext->CopyResource(staging.Get(), target.Get());
        D3D11_MAPPED_SUBRESOURCE mapped{};
        RETURN_IF_FAILED(graphics_->deviceContext->Map(staging.Get(), 0, D3D11_MAP_READ, 0, &mapped));
        const size_t rowBytes = size_t{geometry.width} * 4;
        auto* pixels = static_cast<uint8_t*>(CoTaskMemAlloc(rowBytes * geometry.height));
        if (pixels != nullptr) {
            for (UINT row = 0; row < geometry.height; ++row) {
                memcpy(pixels + row * rowBytes, static_cast<const uint8_t*>(mapped.pData) + size_t{row} * mapped.RowPitch, rowBytes);
            }
        }
        graphics_->deviceContext->Unmap(staging.Get(), 0);
        if (pixels == nullptr) {
            return E_OUTOFMEMORY;
        }
        *command.width = geometry.width;
        *command.height = geometry.height;
        *command.pixels = pixels;
        Flash();
        return S_OK;
    }

    HRESULT StartRecording(const wchar_t* path)
    {
        if (recording_) {
            return HRESULT_FROM_WIN32(ERROR_ALREADY_EXISTS);
        }
        recordPath_ = path;
        recording_ = true;
        lastKeyFrameRequest_ = 0;
        RequestKeyFrame();
        return S_OK;
    }

    HRESULT FinishRecording()
    {
        recording_ = false;
        const std::unique_ptr<duet::Mp4Recorder> finished = std::move(recorder_);
        return finished ? finished->Close() : S_FALSE;
    }

    void RecordPacket(const Packet& packet)
    {
        if (!recording_) {
            return;
        }
        if (packet.flags & duet::PacketCodecConfig) {
            if (recorder_ && recorder_->CodecConfig() != packet.payload) {
                FinishRecording();
                Raise(DUET_VIDEO_RECORDING_ENDED, 0, 0, 0);
            }
            return;
        }
        HRESULT result = S_OK;
        if (!recorder_) {
            const duet::VideoGeometry& geometry = graphics_->decoder.Geometry();
            if ((packet.flags & duet::PacketKeyFrame) == 0 || codecConfig_.empty() || geometry.width == 0) {
                return;
            }
            recorder_ = std::make_unique<duet::Mp4Recorder>();
            result = recorder_->Open(recordPath_.c_str(), geometry.width, geometry.height, codecConfig_);
        }
        if (SUCCEEDED(result)) {
            result = recorder_->Write((packet.flags & duet::PacketKeyFrame) != 0, packet.pts, packet.payload.data(), static_cast<uint32_t>(packet.payload.size()));
        }
        if (FAILED(result)) {
            FinishRecording();
            Raise(DUET_VIDEO_RECORDING_ENDED, result, 0, 0);
        }
    }

    void Raise(int32_t kind, int32_t code, float x, float y, uint32_t modifiers = Modifiers())
    {
        const DuetVideoEvent event{kind, code, x, y, modifiers};
        callback_(context_, &event);
    }

    bool Locate(LPARAM position, float& x, float& y) const
    {
        const LONG width = videoRect_.right - videoRect_.left;
        const LONG height = videoRect_.bottom - videoRect_.top;
        if (!graphics_ || !graphics_->lastFrame || width <= 0 || height <= 0) {
            return false;
        }
        x = static_cast<float>(GET_X_LPARAM(position) - videoRect_.left) / static_cast<float>(width);
        y = static_cast<float>(GET_Y_LPARAM(position) - videoRect_.top) / static_cast<float>(height);
        const bool inside = x >= 0 && x <= 1 && y >= 0 && y <= 1;
        x = (std::clamp)(x, 0.0f, 1.0f);
        y = (std::clamp)(y, 0.0f, 1.0f);
        return inside;
    }

    void Wheel(int32_t kind, WPARAM wParam, LPARAM lParam)
    {
        POINT point{GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam)};
        ScreenToClient(window_, &point);
        float x = 0;
        float y = 0;
        if (Locate(MAKELPARAM(point.x, point.y), x, y)) {
            Raise(kind, GET_WHEEL_DELTA_WPARAM(wParam), x, y);
        }
    }

    void Sizing(WPARAM edge, RECT& rect) const
    {
        const SIZE frame = FrameSize();
        const LONG width = rect.right - rect.left - frame.cx;
        const LONG height = rect.bottom - rect.top - frame.cy;
        if (edge == WMSZ_TOP || edge == WMSZ_BOTTOM) {
            rect.right = rect.left + MulDiv(height, picture_.cx, picture_.cy) + frame.cx;
            return;
        }
        const LONG fitted = MulDiv(width, picture_.cy, picture_.cx) + frame.cy;
        if (edge == WMSZ_TOPLEFT || edge == WMSZ_TOPRIGHT) {
            rect.top = rect.bottom - fitted;
        } else {
            rect.bottom = rect.top + fitted;
        }
    }

    static LRESULT CALLBACK WindowProcedure(HWND window, UINT message, WPARAM wParam, LPARAM lParam)
    {
        if (message == WM_NCCREATE) {
            auto* created = static_cast<DuetVideo*>(reinterpret_cast<CREATESTRUCTW*>(lParam)->lpCreateParams);
            created->window_ = window;
            SetWindowLongPtrW(window, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(created));
        }
        auto* video = reinterpret_cast<DuetVideo*>(GetWindowLongPtrW(window, GWLP_USERDATA));
        return video != nullptr ? video->Handle(message, wParam, lParam) : DefWindowProcW(window, message, wParam, lParam);
    }

    LRESULT Handle(UINT message, WPARAM wParam, LPARAM lParam)
    {
        float x = 0;
        float y = 0;
        switch (message) {
        case WM_LBUTTONDOWN:
        case WM_RBUTTONDOWN:
        case WM_MBUTTONDOWN:
        case WM_LBUTTONDBLCLK:
        case WM_RBUTTONDBLCLK:
        case WM_MBUTTONDBLCLK:
            if (Locate(lParam, x, y)) {
                const auto button = Button(message);
                if (button == DUET_POINTER_LEFT) {
                    SetCapture(window_);
                    pressed_ = true;
                }
                Raise(DUET_VIDEO_POINTER_DOWN, button, x, y);
            }
            return 0;
        case WM_LBUTTONUP:
            if (pressed_) {
                Locate(lParam, x, y);
                Raise(DUET_VIDEO_POINTER_UP, Button(message), x, y);
                pressed_ = false;
                ReleaseCapture();
            }
            return 0;
        case WM_MOUSEMOVE:
            if (pressed_) {
                Locate(lParam, x, y);
                Raise(DUET_VIDEO_POINTER_MOVE, 0, x, y);
            }
            return 0;
        case WM_CANCELMODE:
        case WM_CAPTURECHANGED:
            if (pressed_) {
                pressed_ = false;
                Raise(DUET_VIDEO_POINTER_CANCEL, 0, 0, 0);
                if (message == WM_CANCELMODE) ReleaseCapture();
            }
            return 0;
        case WM_MOUSEWHEEL:
            Wheel(DUET_VIDEO_WHEEL, wParam, lParam);
            return 0;
        case WM_MOUSEHWHEEL:
            Wheel(DUET_VIDEO_HORIZONTAL_WHEEL, wParam, lParam);
            return 0;
        case WM_KEYDOWN:
        case WM_SYSKEYDOWN:
            if (wParam == VK_F11) {
                if ((lParam & (1 << 30)) == 0) {
                    ToggleFullScreen();
                }
                return 0;
            }
            if (wParam == VK_F12) {
                if ((lParam & (1 << 30)) == 0) {
                    Raise(GetKeyState(VK_SHIFT) < 0 ? DUET_VIDEO_RECORD_REQUESTED : DUET_VIDEO_SNAPSHOT_REQUESTED, 0, 0, 0);
                }
                return 0;
            }
            Raise(DUET_VIDEO_KEY_DOWN, static_cast<int32_t>(wParam), 0, 0);
            break;
        case WM_KEYUP:
        case WM_SYSKEYUP:
            if (wParam == VK_F11 || wParam == VK_F12) {
                return 0;
            }
            Raise(DUET_VIDEO_KEY_UP, static_cast<int32_t>(wParam), 0, 0);
            break;
        case WM_CHAR:
            if (wParam >= 0x20 && wParam != 0x7F) {
                Raise(DUET_VIDEO_CHARACTER, static_cast<int32_t>(wParam), 0, 0, Modifiers() & DUET_MODIFIER_SHIFT);
            }
            return 0;
        case WM_NCLBUTTONDBLCLK:
            if (wParam == HTCAPTION) {
                ToggleFullScreen();
                return 0;
            }
            break;
        case WM_CLOSE:
            Raise(DUET_VIDEO_CLOSE, 0, 0, 0);
            return 0;
        case WM_SIZING:
            Sizing(wParam, *reinterpret_cast<RECT*>(lParam));
            return TRUE;
        case WM_GETMINMAXINFO:
            reinterpret_cast<MINMAXINFO*>(lParam)->ptMinTrackSize = {160, 160};
            return 0;
        case WM_DPICHANGED: {
            const auto* suggested = reinterpret_cast<const RECT*>(lParam);
            SetWindowPos(window_, nullptr, suggested->left, suggested->top, suggested->right - suggested->left, suggested->bottom - suggested->top,
                SWP_NOZORDER | SWP_NOACTIVATE);
            return 0;
        }
        case WM_SIZE:
            if (graphics_ && graphics_->swapChain && wParam != SIZE_MINIMIZED) {
                const HRESULT resized = graphics_->swapChain->ResizeBuffers(0, 0, 0, DXGI_FORMAT_UNKNOWN, 0);
                Recover(SUCCEEDED(resized) ? Paint() : resized);
            }
            return 0;
        case WM_PAINT:
            ValidateRect(window_, nullptr);
            if (graphics_ && graphics_->swapChain) {
                Recover(Paint());
            }
            return 0;
        case WM_ERASEBKGND:
            return 1;
        case WM_ENTERSIZEMOVE:
            SetTimer(window_, SizingTimer, USER_TIMER_MINIMUM, nullptr);
            return 0;
        case WM_EXITSIZEMOVE:
            KillTimer(window_, SizingTimer);
            return 0;
        case WM_TIMER:
            if (wParam == FlashTimer) {
                if (graphics_ && graphics_->swapChain) {
                    Recover(Paint());
                }
                if (FlashStrength() == 0.0f) {
                    flashStart_ = 0;
                    KillTimer(window_, FlashTimer);
                }
                return 0;
            }
            Recover(duet::Guard([&] { return Drain(); }));
            return 0;
        case KeyFrameMessage:
            RequestKeyFrame();
            return 0;
        case TitleMessage: {
            std::optional<std::wstring> title;
            {
                std::lock_guard lock(mutex_);
                title.swap(pendingTitle_);
            }
            if (title) {
                SetWindowTextW(window_, title->c_str());
            }
            return 0;
        }
        case CommandMessage: {
            auto* command = reinterpret_cast<Command*>(lParam);
            command->result = duet::Guard([&]() -> HRESULT {
                switch (command->kind) {
                case CommandKind::Snapshot:
                    return TakeSnapshot(*command);
                case CommandKind::StartRecording:
                    return StartRecording(command->path);
                default:
                    return FinishRecording();
                }
            });
            return 0;
        }
        case DestroyMessage:
            DestroyWindow(window_);
            return 0;
        case WM_DESTROY:
            PostQuitMessage(0);
            return 0;
        }
        return DefWindowProcW(window_, message, wParam, lParam);
    }

    uint32_t flags_;
    DuetVideoCallback callback_;
    void* context_;
    std::thread thread_;
    HWND window_ = nullptr;
    duet::UniqueHandle ready_;
    duet::UniqueHandle packetEvent_;
    HRESULT startResult_ = E_PENDING;

    std::mutex mutex_;
    std::deque<Packet> queue_;
    size_t queuedBytes_ = 0;
    std::optional<std::wstring> pendingTitle_;
    bool skipUntilKeyFrame_ = false;
    HRESULT renderResult_ = S_OK;
    duet::LatencyMeter latency_;

    std::unique_ptr<Graphics> graphics_;
    std::array<Presented, 8> presented_{};
    RECT videoRect_{};
    SIZE picture_{};
    ULONGLONG lastKeyFrameRequest_ = 0;
    ULONGLONG lastRebuild_ = 0;
    ULONGLONG flashStart_ = 0;
    std::vector<uint8_t> codecConfig_;
    std::unique_ptr<duet::Mp4Recorder> recorder_;
    std::wstring recordPath_;
    bool recording_ = false;
    bool pressed_ = false;
    bool fullScreen_ = false;
    WINDOWPLACEMENT placement_{};
    UniqueIcon largeIcon_;
    UniqueIcon smallIcon_;
};

extern "C" DUET_MEDIA_API int32_t DuetVideoCreate(const wchar_t* title, int32_t width, int32_t height, uint32_t flags, DuetVideoCallback callback, void* context,
    DuetVideo** video)
{
    return duet::Guard([&]() -> HRESULT {
        auto created = std::make_unique<DuetVideo>(flags, callback, context);
        RETURN_IF_FAILED(created->Create(title, width, height));
        *video = created.release();
        return S_OK;
    });
}

extern "C" DUET_MEDIA_API int32_t DuetVideoPush(DuetVideo* video, uint8_t flags, int64_t ptsMicroseconds, const uint8_t* data, uint32_t size)
{
    return duet::Guard([&] { return video->Push(flags, ptsMicroseconds, data, size); });
}

extern "C" DUET_MEDIA_API int32_t DuetVideoSetTitle(DuetVideo* video, const wchar_t* title)
{
    return duet::Guard([&] { return video->SetTitle(title); });
}

extern "C" DUET_MEDIA_API int32_t DuetVideoSnapshot(DuetVideo* video, uint32_t* width, uint32_t* height, uint8_t** pixels)
{
    return duet::Guard([&] { return video->Snapshot(width, height, pixels); });
}

extern "C" DUET_MEDIA_API int32_t DuetVideoRecord(DuetVideo* video, const wchar_t* path)
{
    return duet::Guard([&] { return video->Record(path); });
}

extern "C" DUET_MEDIA_API void* DuetVideoGetWindow(DuetVideo* video)
{
    return video->Window();
}

extern "C" DUET_MEDIA_API int32_t DuetVideoGetLatency(DuetVideo* video, DuetLatency* latency)
{
    *latency = video->Latency();
    return S_OK;
}

extern "C" DUET_MEDIA_API void DuetVideoDestroy(DuetVideo* video)
{
    const std::unique_ptr<DuetVideo> owned(video);
    owned->Destroy();
}
