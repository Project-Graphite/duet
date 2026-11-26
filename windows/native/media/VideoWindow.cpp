#include "Support.h"
#include "..\shared\H264Decoder.h"

#include <d3d11_4.h>
#include <dxgi1_6.h>
#include <windowsx.h>
#include <wrl/client.h>

#include <array>
#include <deque>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

using Microsoft::WRL::ComPtr;

namespace {

constexpr wchar_t WindowClass[] = L"ProjectGraphite.Duet.Video";
constexpr UINT DestroyMessage = WM_APP + 1;
constexpr UINT KeyFrameMessage = WM_APP + 2;
constexpr UINT_PTR SizingTimer = 1;
constexpr size_t MaxQueuedPackets = 60;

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

uint32_t Modifiers()
{
    return (GetKeyState(VK_SHIFT) < 0 ? DUET_MODIFIER_SHIFT : 0) | (GetKeyState(VK_CONTROL) < 0 ? DUET_MODIFIER_CONTROL : 0) |
        (GetKeyState(VK_MENU) < 0 ? DUET_MODIFIER_ALT : 0);
}

int32_t Button(UINT message)
{
    return message == WM_LBUTTONDOWN || message == WM_LBUTTONUP ? 0 : message == WM_RBUTTONDOWN || message == WM_RBUTTONUP ? 1 : 2;
}

}

struct DuetVideo {
    DuetVideo(uint32_t flags, DuetVideoCallback callback, void* context) : flags_(flags), callback_(callback), context_(context) {}

    HRESULT Create(const wchar_t* title, int32_t width, int32_t height)
    {
        ready_.reset(CreateEventW(nullptr, TRUE, FALSE, nullptr));
        packetEvent_.reset(CreateEventW(nullptr, FALSE, FALSE, nullptr));
        if (!ready_ || !packetEvent_) {
            return duet::LastError();
        }
        thread_ = std::thread(&DuetVideo::Run, this, std::wstring(title), width, height);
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
            if (queue_.size() >= MaxQueuedPackets) {
                latency_.Drop(std::erase_if(queue_, [](const Packet& queued) { return (queued.flags & duet::PacketCodecConfig) == 0; }));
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
            queue_.push_back(std::move(packet));
        }
        return SetEvent(packetEvent_.get()) ? S_OK : duet::LastError();
    }

    DuetLatency Latency()
    {
        std::lock_guard lock(mutex_);
        return latency_.Snapshot();
    }

    void Destroy()
    {
        PostMessageW(window_, DestroyMessage, 0, 0);
        thread_.join();
    }

private:
    void Run(std::wstring title, int32_t width, int32_t height)
    {
        duet::ComScope com;
        duet::MediaFoundationScope mediaFoundation;
        startResult_ = com.Enter(COINIT_APARTMENTTHREADED);
        if (SUCCEEDED(startResult_)) {
            startResult_ = mediaFoundation.Enter();
        }
        if (SUCCEEDED(startResult_)) {
            startResult_ = duet::Guard([&] { return Initialize(title.c_str(), width, height); });
        }
        const bool started = SUCCEEDED(startResult_);
        SetEvent(ready_.get());
        if (!started) {
            if (window_ != nullptr) {
                DestroyWindow(window_);
            }
            return;
        }
        const HANDLE packets = packetEvent_.get();
        for (;;) {
            if (MsgWaitForMultipleObjectsEx(1, &packets, INFINITE, QS_ALLINPUT, MWMO_INPUTAVAILABLE) == WAIT_OBJECT_0) {
                Drain();
            }
            MSG message;
            while (PeekMessageW(&message, nullptr, 0, 0, PM_REMOVE)) {
                if (message.message == WM_QUIT) {
                    return;
                }
                TranslateMessage(&message);
                DispatchMessageW(&message);
            }
        }
    }

    HRESULT Initialize(const wchar_t* title, int32_t width, int32_t height)
    {
        ComPtr<ID3D11DeviceContext> context;
        RETURN_IF_FAILED(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, D3D11_CREATE_DEVICE_VIDEO_SUPPORT | D3D11_CREATE_DEVICE_BGRA_SUPPORT,
            nullptr, 0, D3D11_SDK_VERSION, &device_, nullptr, &context));
        ComPtr<ID3D10Multithread> multithread;
        RETURN_IF_FAILED(device_.As(&multithread));
        multithread->SetMultithreadProtected(TRUE);
        RETURN_IF_FAILED(device_.As(&videoDevice_));
        RETURN_IF_FAILED(context.As(&videoContext_));
        deviceContext_ = context;
        UINT token = 0;
        RETURN_IF_FAILED(MFCreateDXGIDeviceManager(&token, &deviceManager_));
        RETURN_IF_FAILED(deviceManager_->ResetDevice(device_.Get(), token));
        RETURN_IF_FAILED(decoder_.Initialize(deviceManager_.Get()));

        const HINSTANCE instance = GetModuleHandleW(nullptr);
        WNDCLASSEXW windowClass{sizeof windowClass};
        windowClass.lpfnWndProc = &DuetVideo::WindowProcedure;
        windowClass.hInstance = instance;
        windowClass.hCursor = LoadCursorW(nullptr, IDC_ARROW);
        windowClass.lpszClassName = WindowClass;
        if (!RegisterClassExW(&windowClass) && GetLastError() != ERROR_CLASS_ALREADY_EXISTS) {
            return duet::LastError();
        }
        RECT frame{0, 0, width, height};
        if (!AdjustWindowRectEx(&frame, WS_OVERLAPPEDWINDOW, FALSE, 0)) {
            return duet::LastError();
        }
        if (!CreateWindowExW(0, WindowClass, title, WS_OVERLAPPEDWINDOW, CW_USEDEFAULT, CW_USEDEFAULT, frame.right - frame.left, frame.bottom - frame.top,
                nullptr, nullptr, instance, this)) {
            return duet::LastError();
        }

        ComPtr<IDXGIDevice1> dxgiDevice;
        RETURN_IF_FAILED(device_.As(&dxgiDevice));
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
        RETURN_IF_FAILED(factory->CreateSwapChainForHwnd(device_.Get(), window_, &description, nullptr, nullptr, &swapChain_));
        RETURN_IF_FAILED(factory->MakeWindowAssociation(window_, DXGI_MWA_NO_ALT_ENTER));
        ShowWindow(window_, (flags_ & DUET_VIDEO_SHOW_INACTIVE) != 0 ? SW_SHOWNOACTIVATE : SW_SHOWNORMAL);
        return Paint();
    }

    void Drain()
    {
        std::deque<Packet> packets;
        {
            std::lock_guard lock(mutex_);
            packets.swap(queue_);
        }
        ComPtr<IMFSample> latest;
        LONGLONG pushed = 0;
        for (const Packet& packet : packets) {
            ComPtr<IMFSample> frame;
            const HRESULT decoded = decoder_.Decode(packet.flags, packet.pts, packet.payload.data(), static_cast<uint32_t>(packet.payload.size()), frame);
            if (decoder_.WaitingForKeyFrame() && (packet.flags & duet::PacketCodecConfig) == 0 && GetTickCount64() - lastKeyFrameRequest_ >= 1000) {
                lastKeyFrameRequest_ = GetTickCount64();
                Raise(DUET_VIDEO_KEY_FRAME_NEEDED, 0, 0, 0);
            }
            if (SUCCEEDED(decoded) && frame) {
                latest = frame;
                pushed = packet.pushed;
            }
        }
        if (!latest) {
            return;
        }
        lastFrame_ = latest;
        const HRESULT rendered = Render();
        Keep(rendered);
        UINT presentCount = 0;
        if (FAILED(rendered) || FAILED(swapChain_->GetLastPresentCount(&presentCount))) {
            return;
        }
        presented_[presentCount % presented_.size()] = {presentCount, pushed};
        DXGI_FRAME_STATISTICS statistics{};
        if (FAILED(swapChain_->GetFrameStatistics(&statistics))) {
            return;
        }
        Presented& shown = presented_[statistics.PresentCount % presented_.size()];
        if (shown.count == statistics.PresentCount && shown.pushed != 0) {
            std::lock_guard lock(mutex_);
            latency_.Record(duet::Milliseconds(statistics.SyncQPCTime.QuadPart - shown.pushed));
            shown.pushed = 0;
        }
    }

    void Keep(HRESULT result)
    {
        if (FAILED(result)) {
            std::lock_guard lock(mutex_);
            renderResult_ = result;
        }
    }

    HRESULT Paint()
    {
        if (lastFrame_) {
            return Render();
        }
        ComPtr<ID3D11Texture2D> target;
        RETURN_IF_FAILED(swapChain_->GetBuffer(0, IID_PPV_ARGS(&target)));
        ComPtr<ID3D11RenderTargetView> view;
        RETURN_IF_FAILED(device_->CreateRenderTargetView(target.Get(), nullptr, &view));
        const float black[4] = {0, 0, 0, 1};
        deviceContext_->ClearRenderTargetView(view.Get(), black);
        return swapChain_->Present(0, 0);
    }

    HRESULT Render()
    {
        const duet::VideoGeometry& geometry = decoder_.Geometry();
        ComPtr<IMFMediaBuffer> buffer;
        RETURN_IF_FAILED(lastFrame_->GetBufferByIndex(0, &buffer));
        ComPtr<IMFDXGIBuffer> surface;
        RETURN_IF_FAILED(buffer.As(&surface));
        ComPtr<ID3D11Texture2D> texture;
        RETURN_IF_FAILED(surface->GetResource(IID_PPV_ARGS(&texture)));
        UINT slice = 0;
        RETURN_IF_FAILED(surface->GetSubresourceIndex(&slice));
        if (!processor_ || processorWidth_ != geometry.width || processorHeight_ != geometry.height) {
            const D3D11_VIDEO_PROCESSOR_CONTENT_DESC content{D3D11_VIDEO_FRAME_FORMAT_PROGRESSIVE, {60, 1}, geometry.width, geometry.height, {60, 1},
                geometry.width, geometry.height, D3D11_VIDEO_USAGE_OPTIMAL_SPEED};
            RETURN_IF_FAILED(videoDevice_->CreateVideoProcessorEnumerator(&content, &enumerator_));
            RETURN_IF_FAILED(videoDevice_->CreateVideoProcessor(enumerator_.Get(), 0, &processor_));
            videoContext_->VideoProcessorSetStreamAutoProcessingMode(processor_.Get(), 0, FALSE);
            videoContext_->VideoProcessorSetStreamFrameFormat(processor_.Get(), 0, D3D11_VIDEO_FRAME_FORMAT_PROGRESSIVE);
            const D3D11_VIDEO_COLOR black{};
            videoContext_->VideoProcessorSetOutputBackgroundColor(processor_.Get(), FALSE, &black);
            processorWidth_ = geometry.width;
            processorHeight_ = geometry.height;
        }
        D3D11_VIDEO_PROCESSOR_COLOR_SPACE input{};
        input.YCbCr_Matrix = geometry.matrix == MFVideoTransferMatrix_BT601 ? 0 : 1;
        input.Nominal_Range = geometry.fullRange ? D3D11_VIDEO_PROCESSOR_NOMINAL_RANGE_0_255 : D3D11_VIDEO_PROCESSOR_NOMINAL_RANGE_16_235;
        videoContext_->VideoProcessorSetStreamColorSpace(processor_.Get(), 0, &input);
        D3D11_VIDEO_PROCESSOR_COLOR_SPACE output{};
        output.Nominal_Range = D3D11_VIDEO_PROCESSOR_NOMINAL_RANGE_0_255;
        videoContext_->VideoProcessorSetOutputColorSpace(processor_.Get(), &output);

        D3D11_VIDEO_PROCESSOR_INPUT_VIEW_DESC inputDescription{};
        inputDescription.ViewDimension = D3D11_VPIV_DIMENSION_TEXTURE2D;
        inputDescription.Texture2D.ArraySlice = slice;
        ComPtr<ID3D11VideoProcessorInputView> inputView;
        RETURN_IF_FAILED(videoDevice_->CreateVideoProcessorInputView(texture.Get(), enumerator_.Get(), &inputDescription, &inputView));
        ComPtr<ID3D11Texture2D> target;
        RETURN_IF_FAILED(swapChain_->GetBuffer(0, IID_PPV_ARGS(&target)));
        D3D11_VIDEO_PROCESSOR_OUTPUT_VIEW_DESC outputDescription{D3D11_VPOV_DIMENSION_TEXTURE2D};
        ComPtr<ID3D11VideoProcessorOutputView> outputView;
        RETURN_IF_FAILED(videoDevice_->CreateVideoProcessorOutputView(target.Get(), enumerator_.Get(), &outputDescription, &outputView));
        D3D11_TEXTURE2D_DESC targetDescription{};
        target->GetDesc(&targetDescription);

        const RECT source{0, 0, static_cast<LONG>(geometry.width), static_cast<LONG>(geometry.height)};
        videoRect_ = Fit(static_cast<LONG>(targetDescription.Width), static_cast<LONG>(targetDescription.Height), source.right, source.bottom);
        videoContext_->VideoProcessorSetStreamSourceRect(processor_.Get(), 0, TRUE, &source);
        videoContext_->VideoProcessorSetStreamDestRect(processor_.Get(), 0, TRUE, &videoRect_);
        D3D11_VIDEO_PROCESSOR_STREAM stream{};
        stream.Enable = TRUE;
        stream.pInputSurface = inputView.Get();
        RETURN_IF_FAILED(videoContext_->VideoProcessorBlt(processor_.Get(), outputView.Get(), 0, 1, &stream));
        return swapChain_->Present(0, 0);
    }

    void Raise(int32_t kind, int32_t code, float x, float y)
    {
        const DuetVideoEvent event{kind, code, x, y, Modifiers()};
        callback_(context_, &event);
    }

    bool Locate(LPARAM position, float& x, float& y) const
    {
        const LONG width = videoRect_.right - videoRect_.left;
        const LONG height = videoRect_.bottom - videoRect_.top;
        if (width <= 0 || height <= 0) {
            return false;
        }
        x = static_cast<float>(GET_X_LPARAM(position) - videoRect_.left) / static_cast<float>(width);
        y = static_cast<float>(GET_Y_LPARAM(position) - videoRect_.top) / static_cast<float>(height);
        const bool inside = x >= 0 && x <= 1 && y >= 0 && y <= 1;
        x = (std::clamp)(x, 0.0f, 1.0f);
        y = (std::clamp)(y, 0.0f, 1.0f);
        return inside;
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
            if (Locate(lParam, x, y)) {
                SetCapture(window_);
                Raise(DUET_VIDEO_POINTER_DOWN, Button(message), x, y);
            }
            return 0;
        case WM_LBUTTONUP:
        case WM_RBUTTONUP:
        case WM_MBUTTONUP:
            if (GetCapture() == window_) {
                Locate(lParam, x, y);
                Raise(DUET_VIDEO_POINTER_UP, Button(message), x, y);
                if ((wParam & (MK_LBUTTON | MK_RBUTTON | MK_MBUTTON)) == 0) {
                    ReleaseCapture();
                }
            }
            return 0;
        case WM_MOUSEMOVE:
            if (GetCapture() == window_) {
                Locate(lParam, x, y);
                Raise(DUET_VIDEO_POINTER_MOVE, 0, x, y);
            }
            return 0;
        case WM_MOUSEWHEEL: {
            POINT point{GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam)};
            ScreenToClient(window_, &point);
            if (Locate(MAKELPARAM(point.x, point.y), x, y)) {
                Raise(DUET_VIDEO_WHEEL, GET_WHEEL_DELTA_WPARAM(wParam), x, y);
            }
            return 0;
        }
        case WM_KEYDOWN:
        case WM_SYSKEYDOWN:
            Raise(DUET_VIDEO_KEY_DOWN, static_cast<int32_t>(wParam), 0, 0);
            break;
        case WM_KEYUP:
        case WM_SYSKEYUP:
            Raise(DUET_VIDEO_KEY_UP, static_cast<int32_t>(wParam), 0, 0);
            break;
        case WM_CHAR:
            Raise(DUET_VIDEO_CHARACTER, static_cast<int32_t>(wParam), 0, 0);
            return 0;
        case WM_CLOSE:
            Raise(DUET_VIDEO_CLOSE, 0, 0, 0);
            return 0;
        case WM_SIZE:
            if (swapChain_ && wParam != SIZE_MINIMIZED) {
                const HRESULT resized = swapChain_->ResizeBuffers(0, 0, 0, DXGI_FORMAT_UNKNOWN, 0);
                Keep(SUCCEEDED(resized) ? Paint() : resized);
            }
            return 0;
        case WM_PAINT:
            ValidateRect(window_, nullptr);
            if (swapChain_) {
                Keep(Paint());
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
            Drain();
            return 0;
        case KeyFrameMessage:
            Raise(DUET_VIDEO_KEY_FRAME_NEEDED, 0, 0, 0);
            return 0;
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
    bool skipUntilKeyFrame_ = false;
    HRESULT renderResult_ = S_OK;
    duet::LatencyMeter latency_;

    ComPtr<ID3D11Device> device_;
    ComPtr<ID3D11DeviceContext> deviceContext_;
    ComPtr<ID3D11VideoDevice> videoDevice_;
    ComPtr<ID3D11VideoContext> videoContext_;
    ComPtr<IMFDXGIDeviceManager> deviceManager_;
    ComPtr<IDXGISwapChain1> swapChain_;
    ComPtr<ID3D11VideoProcessorEnumerator> enumerator_;
    ComPtr<ID3D11VideoProcessor> processor_;
    UINT processorWidth_ = 0;
    UINT processorHeight_ = 0;
    duet::H264Decoder decoder_;
    ComPtr<IMFSample> lastFrame_;
    std::array<Presented, 8> presented_{};
    RECT videoRect_{};
    ULONGLONG lastKeyFrameRequest_ = 0;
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
