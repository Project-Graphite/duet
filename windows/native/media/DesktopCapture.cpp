#include "Support.h"
#include "../shared/H264Encoder.h"
#include "DesktopGeometry.h"
#include "DisplayPower.h"

#include <d3d11_4.h>
#include <dxgi1_2.h>
#include <windows.foundation.h>
#include <windows.graphics.capture.interop.h>
#include <windows.graphics.directx.direct3d11.interop.h>
#include <winrt/Windows.Foundation.Metadata.h>
#include <winrt/Windows.Graphics.Capture.h>
#include <winrt/Windows.Graphics.DirectX.Direct3D11.h>

#include <algorithm>
#include <atomic>
#include <chrono>
#include <cstring>
#include <memory>
#include <string>
#include <thread>

using Microsoft::WRL::ComPtr;
using namespace duet;

namespace {

using Clock = std::chrono::steady_clock;
using namespace std::chrono_literals;
using namespace winrt::Windows::Graphics::Capture;
namespace CaptureDirectX = winrt::Windows::Graphics::DirectX;

template<typename Visit>
HRESULT Outputs(Visit visit)
{
    ComPtr<IDXGIFactory1> factory;
    RETURN_IF_FAILED(CreateDXGIFactory1(IID_PPV_ARGS(&factory)));
    for (UINT index = 0;; ++index) {
        ComPtr<IDXGIAdapter1> adapter;
        const HRESULT nextAdapter = factory->EnumAdapters1(index, &adapter);
        if (nextAdapter == DXGI_ERROR_NOT_FOUND) return S_OK;
        RETURN_IF_FAILED(nextAdapter);
        for (UINT display = 0;; ++display) {
            ComPtr<IDXGIOutput> output;
            const HRESULT nextOutput = adapter->EnumOutputs(display, &output);
            if (nextOutput == DXGI_ERROR_NOT_FOUND) break;
            RETURN_IF_FAILED(nextOutput);
            DXGI_OUTPUT_DESC desc{};
            if (SUCCEEDED(output->GetDesc(&desc)) && desc.AttachedToDesktop && !visit(adapter.Get(), output.Get(), desc)) return S_OK;
        }
    }
}

std::wstring InputDesktopName()
{
    const HDESK desktop = OpenInputDesktop(0, FALSE, DESKTOP_READOBJECTS);
    if (desktop == nullptr) return {};
    wchar_t name[64]{};
    const bool read = GetUserObjectInformationW(desktop, UOI_NAME, name, sizeof name, nullptr);
    CloseDesktop(desktop);
    return read ? name : L"";
}

bool Interactive()
{
    return _wcsicmp(InputDesktopName().c_str(), L"Default") == 0;
}

int32_t MonitorStatus(const DuetDesktopMonitor* monitor, bool requireDefaultDesktop)
{
    if (requireDefaultDesktop && !Interactive()) return 2;
    if (monitor == nullptr) return 1;
    MONITORINFOEXW info{};
    info.cbSize = sizeof info;
    if (!GetMonitorInfoW(static_cast<HMONITOR>(monitor->handle), &info) || wcscmp(info.szDevice, monitor->device) != 0) return 1;
    const auto& bounds = info.rcMonitor;
    if (bounds.left != monitor->left || bounds.top != monitor->top || bounds.right != monitor->right || bounds.bottom != monitor->bottom) return 1;
    DEVMODEW mode{};
    mode.dmSize = sizeof mode;
    if (!EnumDisplaySettingsW(monitor->device, ENUM_CURRENT_SETTINGS, &mode)) return 0;
    return OrientationMatches(mode.dmFields, mode.dmDisplayOrientation, static_cast<DXGI_MODE_ROTATION>(monitor->rotation)) ? 0 : 1;
}

HRESULT CurrentState(const DuetDesktopMonitor& monitor, bool secure)
{
    const int32_t status = MonitorStatus(&monitor, !secure);
    return status == 0 ? S_OK : status == 2 ? E_ACCESSDENIED : DXGI_ERROR_NOT_FOUND;
}

class ThreadDesktop {
public:
    ThreadDesktop() = default;
    ThreadDesktop(const ThreadDesktop&) = delete;
    ThreadDesktop& operator=(const ThreadDesktop&) = delete;
    ~ThreadDesktop()
    {
        if (current_ != nullptr) CloseDesktop(current_);
    }

    HRESULT Follow()
    {
        const HDESK next = OpenInputDesktop(0, FALSE, GENERIC_ALL);
        if (next == nullptr) return E_ACCESSDENIED;
        wchar_t name[64]{};
        if (!GetUserObjectInformationW(next, UOI_NAME, name, sizeof name, nullptr) || !SetThreadDesktop(next)) {
            const HRESULT failure = HRESULT_FROM_WIN32(GetLastError());
            CloseDesktop(next);
            return failure;
        }
        if (current_ != nullptr) CloseDesktop(current_);
        current_ = next;
        name_ = name;
        return S_OK;
    }

    bool Moved() const { return name_ != InputDesktopName(); }

private:
    HDESK current_ = nullptr;
    std::wstring name_;
};

bool Matches(const DXGI_OUTPUT_DESC& desc, const DuetDesktopMonitor& wanted)
{
    const auto& bounds = desc.DesktopCoordinates;
    return desc.AttachedToDesktop && desc.Monitor == wanted.handle && wcscmp(desc.DeviceName, wanted.device) == 0 &&
        bounds.left == wanted.left && bounds.top == wanted.top && bounds.right == wanted.right && bounds.bottom == wanted.bottom &&
        (desc.Rotation == DXGI_MODE_ROTATION_UNSPECIFIED || wanted.rotation == DXGI_MODE_ROTATION_UNSPECIFIED ||
            desc.Rotation == static_cast<DXGI_MODE_ROTATION>(wanted.rotation));
}

HRESULT Texture(ID3D11Device* device, UINT width, UINT height, DXGI_FORMAT format, UINT bind, bool staging, ID3D11Texture2D** texture)
{
    D3D11_TEXTURE2D_DESC desc{};
    desc.Width = width;
    desc.Height = height;
    desc.MipLevels = 1;
    desc.ArraySize = 1;
    desc.Format = format;
    desc.SampleDesc.Count = 1;
    desc.Usage = staging ? D3D11_USAGE_STAGING : D3D11_USAGE_DEFAULT;
    desc.BindFlags = bind;
    desc.CPUAccessFlags = staging ? D3D11_CPU_ACCESS_READ : 0;
    return device->CreateTexture2D(&desc, nullptr, texture);
}

class VideoProcessor {
public:
    HRESULT Initialize(ID3D11Device* device, ID3D11DeviceContext* context, UINT inputWidth, UINT inputHeight,
        UINT outputWidth, UINT outputHeight, const RECT& placed, const RECT& cleared, UINT fps,
        D3D11_VIDEO_PROCESSOR_ROTATION rotation, DXGI_FORMAT outputFormat)
    {
        RETURN_IF_FAILED(device->QueryInterface(IID_PPV_ARGS(&device_)));
        RETURN_IF_FAILED(context->QueryInterface(IID_PPV_ARGS(&context_)));
        D3D11_VIDEO_PROCESSOR_CONTENT_DESC content{};
        content.InputFrameFormat = D3D11_VIDEO_FRAME_FORMAT_PROGRESSIVE;
        content.InputWidth = inputWidth;
        content.InputHeight = inputHeight;
        content.InputFrameRate = {fps, 1};
        content.OutputFrameRate = {fps, 1};
        content.OutputWidth = outputWidth;
        content.OutputHeight = outputHeight;
        content.Usage = D3D11_VIDEO_USAGE_PLAYBACK_NORMAL;
        RETURN_IF_FAILED(device_->CreateVideoProcessorEnumerator(&content, &enumerator_));
        UINT inputFlags = 0, outputFlags = 0;
        RETURN_IF_FAILED(enumerator_->CheckVideoProcessorFormat(DXGI_FORMAT_B8G8R8A8_UNORM, &inputFlags));
        RETURN_IF_FAILED(enumerator_->CheckVideoProcessorFormat(outputFormat, &outputFlags));
        if (!(inputFlags & D3D11_VIDEO_PROCESSOR_FORMAT_SUPPORT_INPUT) ||
            !(outputFlags & D3D11_VIDEO_PROCESSOR_FORMAT_SUPPORT_OUTPUT)) return DXGI_ERROR_UNSUPPORTED;
        RETURN_IF_FAILED(device_->CreateVideoProcessor(enumerator_.Get(), 0, &processor_));
        context_->VideoProcessorSetStreamAutoProcessingMode(processor_.Get(), 0, FALSE);
        if (rotation != D3D11_VIDEO_PROCESSOR_ROTATION_IDENTITY) {
            D3D11_VIDEO_PROCESSOR_CAPS caps{};
            RETURN_IF_FAILED(enumerator_->GetVideoProcessorCaps(&caps));
            if (!(caps.FeatureCaps & D3D11_VIDEO_PROCESSOR_FEATURE_CAPS_ROTATION)) return DXGI_ERROR_UNSUPPORTED;
            context_->VideoProcessorSetStreamRotation(processor_.Get(), 0, TRUE, rotation);
        }
        const RECT inputRect{0, 0, static_cast<LONG>(inputWidth), static_cast<LONG>(inputHeight)};
        context_->VideoProcessorSetStreamSourceRect(processor_.Get(), 0, TRUE, &inputRect);
        context_->VideoProcessorSetStreamDestRect(processor_.Get(), 0, TRUE, &placed);
        context_->VideoProcessorSetOutputTargetRect(processor_.Get(), TRUE, &cleared);
        const D3D11_VIDEO_COLOR black{.RGBA = {0, 0, 0, 1}};
        context_->VideoProcessorSetOutputBackgroundColor(processor_.Get(), FALSE, &black);
        D3D11_VIDEO_PROCESSOR_COLOR_SPACE color{};
        color.RGB_Range = 0;
        color.YCbCr_Matrix = 1;
        color.Nominal_Range = outputFormat == DXGI_FORMAT_NV12 ? D3D11_VIDEO_PROCESSOR_NOMINAL_RANGE_16_235 :
            D3D11_VIDEO_PROCESSOR_NOMINAL_RANGE_0_255;
        context_->VideoProcessorSetOutputColorSpace(processor_.Get(), &color);
        color.Nominal_Range = D3D11_VIDEO_PROCESSOR_NOMINAL_RANGE_0_255;
        context_->VideoProcessorSetStreamColorSpace(processor_.Get(), 0, &color);
        return S_OK;
    }

    HRESULT Blit(ID3D11Texture2D* from, ID3D11Texture2D* to)
    {
        D3D11_VIDEO_PROCESSOR_INPUT_VIEW_DESC inputDesc{};
        inputDesc.ViewDimension = D3D11_VPIV_DIMENSION_TEXTURE2D;
        ComPtr<ID3D11VideoProcessorInputView> input;
        RETURN_IF_FAILED(device_->CreateVideoProcessorInputView(from, enumerator_.Get(), &inputDesc, &input));
        D3D11_VIDEO_PROCESSOR_OUTPUT_VIEW_DESC outputDesc{};
        outputDesc.ViewDimension = D3D11_VPOV_DIMENSION_TEXTURE2D;
        ComPtr<ID3D11VideoProcessorOutputView> output;
        RETURN_IF_FAILED(device_->CreateVideoProcessorOutputView(to, enumerator_.Get(), &outputDesc, &output));
        D3D11_VIDEO_PROCESSOR_STREAM stream{};
        stream.Enable = TRUE;
        stream.pInputSurface = input.Get();
        return context_->VideoProcessorBlt(processor_.Get(), output.Get(), 0, 1, &stream);
    }

private:
    ComPtr<ID3D11VideoDevice> device_;
    ComPtr<ID3D11VideoContext> context_;
    ComPtr<ID3D11VideoProcessorEnumerator> enumerator_;
    ComPtr<ID3D11VideoProcessor> processor_;
};

std::vector<BYTE> CursorPacket(UINT width, UINT height, UINT hotX, UINT hotY)
{
    std::vector<BYTE> packet(8 + size_t{width} * height * 4);
    const UINT fields[] = {width, height, std::min(hotX, width - 1), std::min(hotY, height - 1)};
    for (size_t i = 0; i < 4; ++i) {
        packet[2 * i] = static_cast<BYTE>(fields[i] >> 8);
        packet[2 * i + 1] = static_cast<BYTE>(fields[i]);
    }
    return packet;
}

void SendSystemCursor(HCURSOR cursor, DuetDesktopPacketCallback send)
{
    struct Drawing {
        ICONINFO icon{};
        HDC dc = nullptr;
        HBITMAP bitmap = nullptr;
        HGDIOBJ previous = nullptr;
        ~Drawing()
        {
            if (previous != nullptr && previous != HGDI_ERROR) SelectObject(dc, previous);
            if (dc != nullptr) DeleteDC(dc);
            if (bitmap != nullptr) DeleteObject(bitmap);
            if (icon.hbmColor != nullptr) DeleteObject(icon.hbmColor);
            if (icon.hbmMask != nullptr) DeleteObject(icon.hbmMask);
        }
    } drawing;
    if (!GetIconInfo(cursor, &drawing.icon)) return;
    BITMAP source{};
    if (!GetObjectW(drawing.icon.hbmColor != nullptr ? drawing.icon.hbmColor : drawing.icon.hbmMask,
        sizeof source, &source)) return;
    const LONG width = source.bmWidth;
    const LONG height = drawing.icon.hbmColor != nullptr ? source.bmHeight : source.bmHeight / 2;
    if (width < 1 || width > 128 || height < 1 || height > 128) return;
    drawing.dc = CreateCompatibleDC(nullptr);
    if (drawing.dc == nullptr) return;
    BITMAPINFO dib{};
    dib.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
    dib.bmiHeader.biWidth = width;
    dib.bmiHeader.biHeight = -height;
    dib.bmiHeader.biPlanes = 1;
    dib.bmiHeader.biBitCount = 32;
    void* bits = nullptr;
    drawing.bitmap = CreateDIBSection(drawing.dc, &dib, DIB_RGB_COLORS, &bits, nullptr, 0);
    if (drawing.bitmap == nullptr) return;
    drawing.previous = SelectObject(drawing.dc, drawing.bitmap);
    if (drawing.previous == nullptr || drawing.previous == HGDI_ERROR) return;
    auto packet = CursorPacket(static_cast<UINT>(width), static_cast<UINT>(height), drawing.icon.xHotspot, drawing.icon.yHotspot);
    const size_t bytes = packet.size() - 8;
    std::memset(bits, 0, bytes);
    if (!DrawIconEx(drawing.dc, 0, 0, cursor, width, height, 0, nullptr, DI_NORMAL)) return;
    GdiFlush();
    std::memcpy(packet.data() + 8, bits, bytes);
    std::memset(bits, 255, bytes);
    if (!DrawIconEx(drawing.dc, 0, 0, cursor, width, height, 0, nullptr, DI_NORMAL)) return;
    GdiFlush();
    const auto* white = static_cast<const BYTE*>(bits);
    for (size_t i = 0; i < bytes; i += 4) {
        auto* pixel = packet.data() + 8 + i;
        const int alpha = std::min(255, 255 - (static_cast<int>(white[i]) - pixel[0]));
        for (size_t channel = 0; channel < 3; ++channel)
            pixel[channel] = alpha == 0 ? 0 : static_cast<BYTE>(std::min(255, (pixel[channel] * 255 + alpha / 2) / alpha));
        pixel[3] = static_cast<BYTE>(alpha);
    }
    send(DUET_PACKET_CURSOR_SHAPE, 0, packet.data(), static_cast<int32_t>(packet.size()));
}

class Cursor {
public:
    HRESULT Update(IDXGIOutputDuplication* duplication, const DXGI_OUTDUPL_FRAME_INFO& frame)
    {
        if (frame.LastMouseUpdateTime.QuadPart != 0) position_ = frame.PointerPosition;
        if (frame.PointerShapeBufferSize != 0) {
            if (frame.PointerShapeBufferSize > MaxPacketPayload) return E_UNEXPECTED;
            shape_.resize(frame.PointerShapeBufferSize);
            UINT required = 0;
            RETURN_IF_FAILED(duplication->GetFramePointerShape(static_cast<UINT>(shape_.size()), shape_.data(), &required, &info_));
            shape_.resize(required);
            ++revision;
        }
        return S_OK;
    }

    bool Visible() const { return position_.Visible && !shape_.empty(); }

    uint64_t revision = 0;

    void SendShape(DuetDesktopPacketCallback send) const
    {
        const bool monochrome = info_.Type == DXGI_OUTDUPL_POINTER_SHAPE_TYPE_MONOCHROME;
        const UINT width = info_.Width;
        const UINT height = monochrome ? info_.Height / 2 : info_.Height;
        if (width == 0 || width > 128 || height == 0 || height > 128 ||
            info_.Pitch < (monochrome ? (width + 7) / 8 : width * 4) ||
            shape_.size() < size_t{info_.Pitch} * info_.Height) return;
        auto packet = CursorPacket(width, height, static_cast<UINT>(std::max(0L, info_.HotSpot.x)),
            static_cast<UINT>(std::max(0L, info_.HotSpot.y)));
        for (UINT y = 0; y < height; ++y) {
            const auto* row = shape_.data() + size_t{y} * info_.Pitch;
            for (UINT x = 0; x < width; ++x) {
                auto* pixel = packet.data() + 8 + (size_t{y} * width + x) * 4;
                if (monochrome) {
                    const BYTE bit = static_cast<BYTE>(0x80u >> (x % 8));
                    const bool keep = (row[x / 8] & bit) != 0;
                    const bool invert = (row[size_t{info_.Pitch} * height + x / 8] & bit) != 0;
                    pixel[0] = pixel[1] = pixel[2] = invert ? 255 : 0;
                    pixel[3] = keep && !invert ? 0 : 255;
                } else {
                    std::memcpy(pixel, row + size_t{x} * 4, 4);
                    if (info_.Type == DXGI_OUTDUPL_POINTER_SHAPE_TYPE_MASKED_COLOR)
                        pixel[3] = pixel[3] != 0 && (pixel[0] | pixel[1] | pixel[2]) == 0 ? 0 : 255;
                }
            }
        }
        send(DUET_PACKET_CURSOR_SHAPE, 0, packet.data(), static_cast<int32_t>(packet.size()));
    }

    HRESULT Draw(ID3D11Device* device, ID3D11DeviceContext* context, ID3D11Texture2D* desktop, LONG width, LONG height)
    {
        const bool monochrome = info_.Type == DXGI_OUTDUPL_POINTER_SHAPE_TYPE_MONOCHROME;
        const LONG cursorHeight = static_cast<LONG>(monochrome ? info_.Height / 2 : info_.Height);
        const LONG left = std::max(0L, position_.Position.x);
        const LONG top = std::max(0L, position_.Position.y);
        const LONG right = std::min(width, position_.Position.x + static_cast<LONG>(info_.Width));
        const LONG bottom = std::min(height, position_.Position.y + cursorHeight);
        if (right <= left || bottom <= top) return S_OK;
        if (info_.Pitch == 0 || shape_.size() < size_t{info_.Pitch} * info_.Height ||
            (monochrome ? (info_.Width + 7) / 8 : info_.Width * 4) > info_.Pitch) return E_UNEXPECTED;

        const UINT patchWidth = static_cast<UINT>(right - left);
        const UINT patchHeight = static_cast<UINT>(bottom - top);
        if (!staging_ || patchWidth != patchWidth_ || patchHeight != patchHeight_) {
            staging_.Reset();
            RETURN_IF_FAILED(Texture(device, patchWidth, patchHeight, DXGI_FORMAT_B8G8R8A8_UNORM, 0, true, &staging_));
            patchWidth_ = patchWidth;
            patchHeight_ = patchHeight;
            pixels_.resize(size_t{patchWidth} * patchHeight * 4);
        }
        const D3D11_BOX rect{static_cast<UINT>(left), static_cast<UINT>(top), 0, static_cast<UINT>(right), static_cast<UINT>(bottom), 1};
        context->CopySubresourceRegion(staging_.Get(), 0, 0, 0, 0, desktop, 0, &rect);
        D3D11_MAPPED_SUBRESOURCE map{};
        RETURN_IF_FAILED(context->Map(staging_.Get(), 0, D3D11_MAP_READ, 0, &map));
        for (UINT y = 0; y < patchHeight; ++y) {
            auto* row = pixels_.data() + size_t{y} * patchWidth * 4;
            std::memcpy(row, static_cast<const BYTE*>(map.pData) + size_t{y} * map.RowPitch, size_t{patchWidth} * 4);
            const size_t sourceY = static_cast<size_t>(top - position_.Position.y) + y;
            const auto* source = shape_.data() + sourceY * info_.Pitch;
            for (UINT x = 0; x < patchWidth; ++x) {
                const size_t sourceX = static_cast<size_t>(left - position_.Position.x) + x;
                auto* pixel = row + size_t{x} * 4;
                if (monochrome) {
                    const BYTE bit = static_cast<BYTE>(0x80u >> (sourceX % 8));
                    const BYTE andMask = source[sourceX / 8] & bit ? 255 : 0;
                    const BYTE xorMask = source[size_t{info_.Pitch} * static_cast<size_t>(cursorHeight) + sourceX / 8] & bit ? 255 : 0;
                    for (size_t i = 0; i < 3; ++i) pixel[i] = (pixel[i] & andMask) ^ xorMask;
                } else {
                    const auto* color = source + sourceX * 4;
                    for (size_t i = 0; i < 3; ++i) {
                        if (info_.Type == DXGI_OUTDUPL_POINTER_SHAPE_TYPE_MASKED_COLOR)
                            pixel[i] = color[3] != 0 ? pixel[i] ^ color[i] : color[i];
                        else
                            pixel[i] = static_cast<BYTE>((color[i] * color[3] + pixel[i] * (255u - color[3]) + 127u) / 255u);
                    }
                }
                pixel[3] = 255;
            }
        }
        context->Unmap(staging_.Get(), 0);
        context->UpdateSubresource(desktop, 0, &rect, pixels_.data(), patchWidth * 4, 0);
        return S_OK;
    }

private:
    DXGI_OUTDUPL_POINTER_POSITION position_{};
    DXGI_OUTDUPL_POINTER_SHAPE_INFO info_{};
    UINT patchWidth_ = 0, patchHeight_ = 0;
    std::vector<BYTE> shape_, pixels_;
    ComPtr<ID3D11Texture2D> staging_;
};

bool OnAdapter(ID3D11Device* device, IDXGIAdapter1* adapter)
{
    ComPtr<IDXGIDevice> dxgi;
    ComPtr<IDXGIAdapter> owner;
    DXGI_ADAPTER_DESC owned{};
    DXGI_ADAPTER_DESC1 wanted{};
    return SUCCEEDED(device->QueryInterface(IID_PPV_ARGS(&dxgi))) && SUCCEEDED(dxgi->GetAdapter(&owner)) &&
        SUCCEEDED(owner->GetDesc(&owned)) && SUCCEEDED(adapter->GetDesc1(&wanted)) &&
        owned.AdapterLuid.LowPart == wanted.AdapterLuid.LowPart && owned.AdapterLuid.HighPart == wanted.AdapterLuid.HighPart;
}

class DesktopSource {
public:
    HRESULT Initialize(const DuetDesktopMonitor& monitor, UINT fps, bool secure, bool graphicsOnly, ID3D11Device* shared)
    {
        RETURN_IF_FAILED(CurrentState(monitor, secure));
        desktopWidth_ = monitor.right - monitor.left;
        desktopHeight_ = monitor.bottom - monitor.top;
        fps_ = fps;
        const HRESULT duplicated = graphicsOnly ? DXGI_ERROR_UNSUPPORTED : OpenDuplication(monitor, shared);
        if (FAILED(duplicated)) {
            if (!Interactive()) return duplicated;
            RETURN_IF_FAILED(OpenGraphics(monitor, shared));
        }
        return Texture(device_.Get(), desktopWidth_, desktopHeight_, DXGI_FORMAT_B8G8R8A8_UNORM, D3D11_BIND_RENDER_TARGET, false, &working_);
    }

    ~DesktopSource()
    {
        if (auto session = captureSession_.try_as<ABI::Windows::Foundation::IClosable>()) session->Close();
        if (auto pool = framePool_.try_as<ABI::Windows::Foundation::IClosable>()) pool->Close();
    }

    ID3D11Device* Device() const { return device_.Get(); }
    ID3D11DeviceContext* Context() const { return context_.Get(); }
    UINT Width() const { return static_cast<UINT>(desktopWidth_); }
    UINT Height() const { return static_cast<UINT>(desktopHeight_); }
    const Cursor& Pointer() const { return cursor_; }
    bool HasImage() const { return imaged_; }
    bool UsesGraphicsCapture() const { return framePool_ != nullptr; }

private:
    HRESULT OpenDevice(IDXGIAdapter1* adapter, ID3D11Device* shared)
    {
        if (shared != nullptr && (adapter == nullptr || OnAdapter(shared, adapter))) {
            device_ = shared;
            shared->GetImmediateContext(context_.ReleaseAndGetAddressOf());
            return S_OK;
        }
        RETURN_IF_FAILED(D3D11CreateDevice(adapter, adapter ? D3D_DRIVER_TYPE_UNKNOWN : D3D_DRIVER_TYPE_HARDWARE, nullptr,
            D3D11_CREATE_DEVICE_BGRA_SUPPORT | D3D11_CREATE_DEVICE_VIDEO_SUPPORT, nullptr, 0, D3D11_SDK_VERSION,
            device_.ReleaseAndGetAddressOf(), nullptr, context_.ReleaseAndGetAddressOf()));
        ComPtr<ID3D11Multithread> multithread;
        RETURN_IF_FAILED(context_.As(&multithread));
        multithread->SetMultithreadProtected(TRUE);
        return S_OK;
    }

    HRESULT OpenDuplication(const DuetDesktopMonitor& monitor, ID3D11Device* shared)
    {
        ComPtr<IDXGIAdapter1> adapter;
        ComPtr<IDXGIOutput> selected;
        RETURN_IF_FAILED(Outputs([&](IDXGIAdapter1* candidate, IDXGIOutput* output, const DXGI_OUTPUT_DESC& desc) {
            if (!Matches(desc, monitor)) return true;
            adapter = candidate;
            selected = output;
            return false;
        }));
        if (!adapter) return DXGI_ERROR_NOT_FOUND;
        RETURN_IF_FAILED(OpenDevice(adapter.Get(), shared));
        ComPtr<IDXGIOutput1> output;
        RETURN_IF_FAILED(selected.As(&output));
        RETURN_IF_FAILED(output->DuplicateOutput(device_.Get(), &duplication_));
        DXGI_OUTDUPL_DESC desc{};
        duplication_->GetDesc(&desc);
        rotation_ = desc.Rotation;
        return S_OK;
    }

    HRESULT OpenGraphics(const DuetDesktopMonitor& monitor, ID3D11Device* shared) try
    {
        if (!GraphicsCaptureSession::IsSupported() ||
            !winrt::Windows::Foundation::Metadata::ApiInformation::IsPropertyPresent(
                L"Windows.Graphics.Capture.GraphicsCaptureSession", L"IsCursorCaptureEnabled")) return DXGI_ERROR_UNSUPPORTED;
        RETURN_IF_FAILED(OpenDevice(nullptr, shared));
        ComPtr<IDXGIDevice> dxgi;
        RETURN_IF_FAILED(device_.As(&dxgi));
        winrt::com_ptr<::IInspectable> device;
        RETURN_IF_FAILED(CreateDirect3D11DeviceFromDXGIDevice(dxgi.Get(), device.put()));
        GraphicsCaptureItem item{nullptr};
        const auto factory = winrt::get_activation_factory<GraphicsCaptureItem, IGraphicsCaptureItemInterop>();
        RETURN_IF_FAILED(factory->CreateForMonitor(static_cast<HMONITOR>(monitor.handle), winrt::guid_of<GraphicsCaptureItem>(), winrt::put_abi(item)));
        framePool_ = Direct3D11CaptureFramePool::CreateFreeThreaded(device.as<CaptureDirectX::Direct3D11::IDirect3DDevice>(),
            CaptureDirectX::DirectXPixelFormat::B8G8R8A8UIntNormalized, 2, {desktopWidth_, desktopHeight_});
        captureSession_ = framePool_.CreateCaptureSession(item);
        captureSession_.StartCapture();
        return S_OK;
    }
    catch (const winrt::hresult_error& error)
    {
        return error.code();
    }

    HRESULT AcquireGraphics(bool localCursor, bool& changed, UINT wait) try
    {
        if (graphicsLocalCursor_ != localCursor) {
            captureSession_.IsCursorCaptureEnabled(!localCursor);
            graphicsLocalCursor_ = localCursor;
        }
        auto frame = framePool_.TryGetNextFrame();
        if (!frame) {
            if (wait != 0) std::this_thread::sleep_for(std::chrono::milliseconds(wait / 2));
            return S_OK;
        }
        while (auto newer = framePool_.TryGetNextFrame()) frame = newer;
        const auto size = frame.ContentSize();
        if (size.Width != desktopWidth_ || size.Height != desktopHeight_) return DXGI_ERROR_NOT_FOUND;
        ComPtr<ID3D11Texture2D> image;
        RETURN_IF_FAILED(frame.Surface().as<::Windows::Graphics::DirectX::Direct3D11::IDirect3DDxgiInterfaceAccess>()->GetInterface(IID_PPV_ARGS(&image)));
        if (!raw_) RETURN_IF_FAILED(Texture(device_.Get(), desktopWidth_, desktopHeight_, DXGI_FORMAT_B8G8R8A8_UNORM, 0, false, &raw_));
        context_->CopyResource(raw_.Get(), image.Get());
        imaged_ = true;
        changed = true;
        return S_OK;
    }
    catch (const winrt::hresult_error& error)
    {
        return error.code();
    }

public:
    HRESULT Acquire(bool localCursor, bool& changed, UINT wait)
    {
        if (framePool_) return AcquireGraphics(localCursor, changed, wait);
        DXGI_OUTDUPL_FRAME_INFO frame{};
        ComPtr<IDXGIResource> resource;
        const HRESULT result = duplication_->AcquireNextFrame(wait, &frame, &resource);
        if (result == DXGI_ERROR_WAIT_TIMEOUT) return S_OK;
        RETURN_IF_FAILED(result);
        HRESULT copied = cursor_.Update(duplication_.Get(), frame);
        if (SUCCEEDED(copied)) {
            if (frame.LastPresentTime.QuadPart != 0) {
                ComPtr<ID3D11Texture2D> acquired;
                copied = resource.As(&acquired);
                if (SUCCEEDED(copied) && !raw_) copied = Adopt(acquired.Get());
                if (SUCCEEDED(copied)) {
                    context_->CopyResource(raw_.Get(), acquired.Get());
                    imaged_ = true;
                    changed = true;
                }
            } else if (!localCursor && imaged_ && (frame.LastMouseUpdateTime.QuadPart != 0 || frame.PointerShapeBufferSize != 0)) {
                changed = true;
            }
        }
        const HRESULT released = duplication_->ReleaseFrame();
        return FAILED(copied) ? copied : released;
    }

    HRESULT Picture(bool localCursor, ID3D11Texture2D** picture)
    {
        *picture = raw_.Get();
        const bool drawCursor = !localCursor && cursor_.Visible();
        if (rotated_) {
            RETURN_IF_FAILED(rotate_.Blit(raw_.Get(), working_.Get()));
            *picture = working_.Get();
        } else if (drawCursor) {
            context_->CopyResource(working_.Get(), raw_.Get());
            *picture = working_.Get();
        }
        return drawCursor ? cursor_.Draw(device_.Get(), context_.Get(), *picture, desktopWidth_, desktopHeight_) : S_OK;
    }

private:
    HRESULT Adopt(ID3D11Texture2D* acquired)
    {
        D3D11_TEXTURE2D_DESC image{};
        acquired->GetDesc(&image);
        const DesktopImageFit fit = FitDesktopImage(image.Width, image.Height, desktopWidth_, desktopHeight_, rotation_);
        if (fit == DesktopImageFit::Mismatch) return DXGI_ERROR_NOT_FOUND;
        if (fit == DesktopImageFit::Rotate) {
            const RECT whole{0, 0, desktopWidth_, desktopHeight_};
            RETURN_IF_FAILED(rotate_.Initialize(device_.Get(), context_.Get(), image.Width, image.Height, desktopWidth_, desktopHeight_, whole, whole, fps_,
                static_cast<D3D11_VIDEO_PROCESSOR_ROTATION>(rotation_ - DXGI_MODE_ROTATION_IDENTITY), DXGI_FORMAT_B8G8R8A8_UNORM));
        }
        RETURN_IF_FAILED(Texture(device_.Get(), image.Width, image.Height, DXGI_FORMAT_B8G8R8A8_UNORM, 0, false, &raw_));
        rotated_ = fit == DesktopImageFit::Rotate;
        return S_OK;
    }

    LONG desktopWidth_ = 0, desktopHeight_ = 0;
    UINT fps_ = 0;
    DXGI_MODE_ROTATION rotation_ = DXGI_MODE_ROTATION_IDENTITY;
    bool rotated_ = false;
    bool imaged_ = false;
    ComPtr<IDXGIOutputDuplication> duplication_;
    Direct3D11CaptureFramePool framePool_{nullptr};
    GraphicsCaptureSession captureSession_{nullptr};
    bool graphicsLocalCursor_ = false;
    ComPtr<ID3D11Device> device_;
    ComPtr<ID3D11DeviceContext> context_;
    ComPtr<ID3D11Texture2D> raw_, working_;
    VideoProcessor rotate_;
    Cursor cursor_;
};

HRESULT CurrentState(const std::vector<DuetDesktopMonitor>& monitors, bool secure)
{
    for (const auto& monitor : monitors) RETURN_IF_FAILED(CurrentState(monitor, secure));
    return S_OK;
}

class Composition {
public:
    HRESULT Initialize(const std::vector<DuetDesktopMonitor>& monitors, UINT width, UINT height, UINT fps, bool secure, bool graphicsOnly)
    {
        width_ = width;
        height_ = height;
        std::vector<RECT> areas;
        for (const auto& monitor : monitors) areas.push_back({monitor.left, monitor.top, monitor.right, monitor.bottom});
        const RECT bounds = DesktopBounds(areas.data(), areas.size());
        const RECT whole{0, 0, static_cast<LONG>(width), static_cast<LONG>(height)};
        parts_.reserve(monitors.size());
        for (const auto& monitor : monitors) {
            auto& part = parts_.emplace_back();
            part.source = std::make_unique<DesktopSource>();
            RETURN_IF_FAILED(part.source->Initialize(monitor, fps, secure, graphicsOnly, parts_.size() == 1 ? nullptr : Device()));
            const RECT placed = PlaceInPicture(bounds, areas[parts_.size() - 1], width, height);
            RETURN_IF_FAILED(part.convert.Initialize(Device(), Context(), part.source->Width(), part.source->Height(), width, height,
                placed, parts_.size() == 1 ? whole : placed, fps, D3D11_VIDEO_PROCESSOR_ROTATION_IDENTITY, DXGI_FORMAT_NV12));
            if (part.source->Device() == Device()) continue;
            RETURN_IF_FAILED(Texture(part.source->Device(), part.source->Width(), part.source->Height(), DXGI_FORMAT_B8G8R8A8_UNORM, 0, true, &part.readable));
            RETURN_IF_FAILED(Texture(Device(), part.source->Width(), part.source->Height(), DXGI_FORMAT_B8G8R8A8_UNORM, D3D11_BIND_RENDER_TARGET, false, &part.bridged));
        }
        pointer_ = &parts_.front().source->Pointer();
        return S_OK;
    }

    ID3D11Device* Device() const { return parts_.front().source->Device(); }
    ID3D11DeviceContext* Context() const { return parts_.front().source->Context(); }
    const Cursor& Pointer() const { return *pointer_; }
    uint64_t PointerRevision() const { return revision_; }
    bool HasImage() const { return std::all_of(parts_.begin(), parts_.end(), [](const Part& part) { return part.source->HasImage(); }); }
    bool UsesGraphicsCapture() const { return std::all_of(parts_.begin(), parts_.end(), [](const Part& part) { return part.source->UsesGraphicsCapture(); }); }

    HRESULT Acquire(bool localCursor, bool& changed, UINT wait)
    {
        for (auto& part : parts_) {
            bool fresh = false;
            RETURN_IF_FAILED(part.source->Acquire(localCursor, fresh, &part == &parts_.front() ? wait : 0));
            part.stale |= fresh;
            changed |= fresh;
            if (part.source->Pointer().revision == part.shape) continue;
            part.shape = part.source->Pointer().revision;
            pointer_ = &part.source->Pointer();
            ++revision_;
        }
        return S_OK;
    }

    HRESULT Convert(bool gpu, bool localCursor, IMFMediaBuffer** buffer)
    {
        ComPtr<ID3D11Texture2D> encoded;
        if (gpu) {
            RETURN_IF_FAILED(Texture(Device(), width_, height_, DXGI_FORMAT_NV12, D3D11_BIND_RENDER_TARGET, false, &encoded));
        } else {
            if (!converted_) {
                RETURN_IF_FAILED(Texture(Device(), width_, height_, DXGI_FORMAT_NV12, D3D11_BIND_RENDER_TARGET, false, &converted_));
                RETURN_IF_FAILED(Texture(Device(), width_, height_, DXGI_FORMAT_NV12, 0, true, &staging_));
            }
            encoded = converted_;
        }
        for (auto& part : parts_) {
            ID3D11Texture2D* picture = nullptr;
            RETURN_IF_FAILED(part.source->Picture(localCursor, &picture));
            if (part.bridged) {
                if (part.stale || localCursor != drewLocal_) RETURN_IF_FAILED(Bridge(part, picture));
                picture = part.bridged.Get();
            }
            part.stale = false;
            RETURN_IF_FAILED(part.convert.Blit(picture, encoded.Get()));
        }
        drewLocal_ = localCursor;
        if (gpu) {
            Context()->Flush();
            return MFCreateDXGISurfaceBuffer(__uuidof(ID3D11Texture2D), encoded.Get(), 0, FALSE, buffer);
        }

        const DWORD length = width_ * height_ * 3 / 2;
        ComPtr<IMFMediaBuffer> cpu;
        RETURN_IF_FAILED(MFCreateMemoryBuffer(length, &cpu));
        {
            BufferLock lock(cpu.Get());
            RETURN_IF_FAILED(lock.Lock());
            Context()->CopyResource(staging_.Get(), encoded.Get());
            D3D11_MAPPED_SUBRESOURCE map{};
            RETURN_IF_FAILED(Context()->Map(staging_.Get(), 0, D3D11_MAP_READ, 0, &map));
            for (UINT row = 0; row < height_ + height_ / 2; ++row) {
                std::memcpy(lock.Data() + size_t{row} * width_, static_cast<const BYTE*>(map.pData) + size_t{row} * map.RowPitch, width_);
            }
            Context()->Unmap(staging_.Get(), 0);
        }
        RETURN_IF_FAILED(cpu->SetCurrentLength(length));
        *buffer = cpu.Detach();
        return S_OK;
    }

private:
    struct Part {
        std::unique_ptr<DesktopSource> source;
        VideoProcessor convert;
        ComPtr<ID3D11Texture2D> readable, bridged;
        bool stale = true;
        uint64_t shape = 0;
    };

    HRESULT Bridge(const Part& part, ID3D11Texture2D* picture)
    {
        auto* const context = part.source->Context();
        context->CopyResource(part.readable.Get(), picture);
        D3D11_MAPPED_SUBRESOURCE map{};
        RETURN_IF_FAILED(context->Map(part.readable.Get(), 0, D3D11_MAP_READ, 0, &map));
        Context()->UpdateSubresource(part.bridged.Get(), 0, nullptr, map.pData, map.RowPitch, 0);
        context->Unmap(part.readable.Get(), 0);
        return S_OK;
    }

    UINT width_ = 0, height_ = 0;
    std::vector<Part> parts_;
    const Cursor* pointer_ = nullptr;
    uint64_t revision_ = 0;
    bool drewLocal_ = false;
    ComPtr<ID3D11Texture2D> converted_, staging_;
};

class Pause {
public:
    void For(std::chrono::microseconds time)
    {
        LARGE_INTEGER due{};
        due.QuadPart = -10 * time.count();
        if (timer_ && SetWaitableTimer(timer_.get(), &due, 0, nullptr, nullptr, FALSE)) WaitForSingleObject(timer_.get(), INFINITE);
        else std::this_thread::sleep_for(time);
    }

private:
    UniqueHandle timer_{CreateWaitableTimerExW(nullptr, nullptr, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS)};
};

}

struct DuetDesktopCapture {
    std::vector<DuetDesktopMonitor> monitors;
    UINT width, height, fps, bitrate;
    DuetDesktopPacketCallback send;
    DuetDesktopEndedCallback ended;
    bool secure;

    std::atomic<bool> stopping{false};
    std::atomic<bool> keyFrame{true};
    std::atomic<bool> localCursor{false};
    std::thread worker;

    HRESULT Run()
    {
        ComScope com;
        RETURN_IF_FAILED(com.Enter(COINIT_MULTITHREADED));
        MediaFoundationScope media;
        RETURN_IF_FAILED(media.Enter());
        ThreadDesktop desktop;
        std::unique_ptr<Composition> source;
        std::unique_ptr<H264Encoder> encoder;
        bool changed = false;
        uint64_t sentShape = 0;
        HCURSOR sentSystemCursor = nullptr;
        bool local = false;
        size_t awaited = 0;
        const auto origin = Clock::now();
        auto lastOpened = origin;
        const auto open = [&](bool graphicsOnly) -> HRESULT {
            encoder.reset();
            source = std::make_unique<Composition>();
            if (secure) RETURN_IF_FAILED(desktop.Follow());
            RETURN_IF_FAILED(source->Initialize(monitors, width, height, fps, secure, graphicsOnly));
            encoder = std::make_unique<H264Encoder>();
            RETURN_IF_FAILED(encoder->Initialize(width, height, fps, bitrate, source->Device(), 10));
            keyFrame = true;
            changed = false;
            sentShape = 0;
            sentSystemCursor = nullptr;
            awaited = 0;
            lastOpened = Clock::now();
            return S_OK;
        };
        const auto reopen = [&]() -> HRESULT {
            HRESULT result = open(false);
            for (const auto begin = Clock::now(); secure && FAILED(result) && !stopping && Clock::now() - begin < 5s;) {
                std::this_thread::sleep_for(100ms);
                result = open(false);
            }
            return result;
        };
        DisplayPower display;
        if (secure) RETURN_IF_FAILED(desktop.Follow());
        display.KeepOn();
        for (const auto begin = Clock::now(); display.Off() && !stopping && Clock::now() - begin < 3s;) std::this_thread::sleep_for(20ms);
        RETURN_IF_FAILED(reopen());
        const auto interval = std::chrono::nanoseconds(1'000'000'000 / fps);
        auto checkedAt = origin;
        auto lastFrame = origin - 1s;
        auto due = origin;
        auto lastOutput = origin;
        auto activeAt = origin;
        bool triedEarlyGraphics = false;
        std::vector<EncodedPacket> packets;
        Pause pause;
        while (!stopping) {
            auto now = Clock::now();
            if (now - checkedAt >= 100ms) {
                RETURN_IF_FAILED(CurrentState(monitors, secure));
                checkedAt = now;
                display.KeepOn();
                if (secure && desktop.Moved()) {
                    RETURN_IF_FAILED(reopen());
                    continue;
                }
            }
            const bool encoding = awaited != 0 && now - lastFrame < 100ms;
            const bool active = changed || encoding;
            const bool polling = monitors.size() > 1 || active;
            if (active) activeAt = now;
            const HRESULT captured = source->Acquire(local, changed, polling ? 0 : now - activeAt > 2s ? 33 : 8);
            if (FAILED(captured)) {
                RETURN_IF_FAILED(CurrentState(monitors, secure));
                if (!source->UsesGraphicsCapture() && !source->HasImage() &&
                    (captured == DXGI_ERROR_NOT_FOUND || captured == DXGI_ERROR_ACCESS_LOST) && Interactive()) {
                    RETURN_IF_FAILED(open(true));
                    continue;
                }
                if (captured != DXGI_ERROR_ACCESS_LOST || (!secure && now - lastOpened < 500ms)) return captured;
                if (secure && now - lastOpened < 500ms) std::this_thread::sleep_for(100ms);
                RETURN_IF_FAILED(reopen());
                continue;
            }
            const bool requestedCursor = localCursor.load();
            if (requestedCursor != local) {
                local = requestedCursor;
                sentShape = 0;
                sentSystemCursor = nullptr;
                changed = true;
            }
            if (local && sentShape != source->PointerRevision()) {
                source->Pointer().SendShape(send);
                sentShape = source->PointerRevision();
            } else if (local && sentShape == 0) {
                CURSORINFO cursor{};
                cursor.cbSize = sizeof cursor;
                if (GetCursorInfo(&cursor) && cursor.hCursor != nullptr && cursor.hCursor != sentSystemCursor) {
                    SendSystemCursor(cursor.hCursor, send);
                    sentSystemCursor = cursor.hCursor;
                }
            }
            RETURN_IF_FAILED(encoder->Poll(packets));
            now = Clock::now();
            const bool force = keyFrame.load();
            bool worked = !packets.empty();
            if (source->HasImage() && encoder->CanAccept() && now + interval / 4 >= due &&
                (changed || force || now - lastFrame >= 1s)) {
                ComPtr<IMFMediaBuffer> frame;
                RETURN_IF_FAILED(source->Convert(encoder->UsesTextures(), local, &frame));
                if (keyFrame.exchange(false)) RETURN_IF_FAILED(encoder->ForceKeyFrame());
                RETURN_IF_FAILED(encoder->Encode(frame.Get(), NowMicroseconds() * 10, packets));
                lastFrame = now;
                due = (std::max)(due, now) + interval;
                changed = false;
                ++awaited;
                worked = true;
            }
            for (const auto& packet : packets) {
                if (stopping) return S_OK;
                if (send(packet.flags, packet.pts, packet.data.data(), static_cast<int32_t>(packet.data.size())) != 0) keyFrame = true;
                if (packet.flags != PacketCodecConfig && awaited != 0) --awaited;
                lastOutput = now;
            }
            packets.clear();
            if (!triedEarlyGraphics && !source->UsesGraphicsCapture() && !source->HasImage() && now - lastOpened >= 650ms && Interactive()) {
                triedEarlyGraphics = true;
                auto previousSource = std::move(source);
                auto previousEncoder = std::move(encoder);
                if (SUCCEEDED(open(true))) continue;
                source = std::move(previousSource);
                encoder = std::move(previousEncoder);
            }
            if (now - (std::max)(lastOutput, lastOpened) > 5s) {
                if (!source->UsesGraphicsCapture() && !source->HasImage() && Interactive()) {
                    RETURN_IF_FAILED(open(true));
                    continue;
                }
                return HRESULT_FROM_WIN32(ERROR_TIMEOUT);
            }
            if (polling && !worked) {
                const auto untilDue = std::chrono::duration_cast<std::chrono::microseconds>(due - interval / 4 - now);
                pause.For(encoding ? 1000us : changed ? std::clamp(untilDue, 0us, 1000us) : now - activeAt > 2s ? 16000us : now - activeAt > 250ms ? 8000us : 2000us);
            }
        }
        return S_OK;
    }
};

int32_t DuetDesktopMonitors(DuetDesktopMonitorCallback callback)
{
    if (callback == nullptr) return E_INVALIDARG;
    return Guard([&]() {
        const auto visit = [](HMONITOR handle, HDC, LPRECT, LPARAM data) -> BOOL {
            MONITORINFOEXW info{};
            info.cbSize = sizeof info;
            if (!GetMonitorInfoW(handle, &info)) return TRUE;
            const auto& bounds = info.rcMonitor;
            DuetDesktopMonitor monitor{};
            monitor.handle = handle;
            monitor.left = bounds.left;
            monitor.top = bounds.top;
            monitor.right = bounds.right;
            monitor.bottom = bounds.bottom;
            monitor.primary = (info.dwFlags & MONITORINFOF_PRIMARY) != 0;
            DEVMODEW mode{};
            mode.dmSize = sizeof mode;
            monitor.refresh = 60;
            if (EnumDisplaySettingsW(info.szDevice, ENUM_CURRENT_SETTINGS, &mode)) {
                if ((mode.dmFields & DM_DISPLAYFREQUENCY) && mode.dmDisplayFrequency > 1)
                    monitor.refresh = static_cast<int32_t>(mode.dmDisplayFrequency);
                if (mode.dmFields & DM_DISPLAYORIENTATION) monitor.rotation = mode.dmDisplayOrientation + DXGI_MODE_ROTATION_IDENTITY;
            }
            wcscpy_s(monitor.device, info.szDevice);
            reinterpret_cast<DuetDesktopMonitorCallback>(data)(&monitor);
            return TRUE;
        };
        return EnumDisplayMonitors(nullptr, nullptr, visit, reinterpret_cast<LPARAM>(callback)) ? S_OK : HRESULT_FROM_WIN32(GetLastError());
    });
}

int32_t DuetDesktopStatus(const DuetDesktopMonitor* monitor)
{
    return MonitorStatus(monitor, true);
}

int32_t DuetDesktopStart(const DuetDesktopMonitor* monitors, int32_t count, int32_t width, int32_t height, int32_t fps, int32_t bitrate,
    uint32_t flags, DuetDesktopPacketCallback packet, DuetDesktopEndedCallback ended, DuetDesktopCapture** capture)
{
    if (capture == nullptr) return E_INVALIDARG;
    *capture = nullptr;
    if ((flags & ~static_cast<uint32_t>(DUET_DESKTOP_SECURE)) != 0 || monitors == nullptr || count < 1 || count > DUET_DESKTOP_MAX_MONITORS ||
        packet == nullptr || ended == nullptr || width < 2 || height < 2 ||
        width > 3840 || height > 3840 || ((width | height) & 1) || fps < 1 || fps > 120 || bitrate < 100000 || bitrate > 50000000) return E_INVALIDARG;

    return Guard([&]() {
        auto started = std::make_unique<DuetDesktopCapture>();
        started->monitors.assign(monitors, monitors + count);
        started->width = static_cast<UINT>(width);
        started->height = static_cast<UINT>(height);
        started->fps = static_cast<UINT>(fps);
        started->bitrate = static_cast<UINT>(bitrate);
        started->send = packet;
        started->ended = ended;
        started->secure = (flags & DUET_DESKTOP_SECURE) != 0;
        started->worker = std::thread([active = started.get()] {
            const HRESULT result = Guard([&]() { return active->Run(); });
            if (FAILED(result) && !active->stopping) {
                const int32_t reason = !active->secure && !Interactive() ? 2 : result == DXGI_ERROR_NOT_FOUND ? 1 :
                    result == HRESULT_FROM_WIN32(ERROR_TIMEOUT) ? 3 : 0;
                active->ended(reason, result);
            }
        });
        *capture = started.release();
        return S_OK;
    });
}

void DuetDesktopKeyFrame(DuetDesktopCapture* capture)
{
    if (capture != nullptr) capture->keyFrame = true;
}

void DuetDesktopLocalCursor(DuetDesktopCapture* capture, int32_t local)
{
    if (capture != nullptr) capture->localCursor = local != 0;
}

void DuetDesktopStop(DuetDesktopCapture* capture)
{
    if (capture == nullptr) return;
    capture->stopping = true;
    capture->worker.join();
    delete capture;
}
