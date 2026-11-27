#include "CameraLink.h"
#include "Support.h"

#include <mfvirtualcamera.h>
#include <wrl/client.h>

using Microsoft::WRL::ComPtr;

struct DuetCamera {
    duet::MediaFoundationScope mediaFoundation;
    duet::CameraLink link;
    ComPtr<IMFVirtualCamera> device;
};

extern "C" DUET_MEDIA_API int32_t DuetCameraStart(const wchar_t* friendlyName, DuetCameraCallback callback, void* context, DuetCamera** camera)
{
    if (!duet::SupportsVirtualCamera()) {
        return HRESULT_FROM_WIN32(ERROR_NOT_SUPPORTED);
    }
    return duet::Guard([&]() -> HRESULT {
        auto created = std::make_unique<DuetCamera>();
        RETURN_IF_FAILED(created->mediaFoundation.Enter());
        RETURN_IF_FAILED(created->link.Start([callback, context](int32_t kind, uint32_t client, uint32_t width, uint32_t height, uint32_t fps, DWORD) {
            callback(context, kind, client, width, height, fps);
        }, duet::CameraPipeName));
        RETURN_IF_FAILED(MFCreateVirtualCamera(MFVirtualCameraType_SoftwareCameraSource, MFVirtualCameraLifetime_Session, MFVirtualCameraAccess_CurrentUser,
            friendlyName, duet::CameraSourceId, nullptr, 0, &created->device));
        RETURN_IF_FAILED(created->device->Start(nullptr));
        *camera = created.release();
        return S_OK;
    });
}

extern "C" DUET_MEDIA_API int32_t DuetCameraPush(DuetCamera* camera, uint8_t flags, int64_t ptsMicroseconds, const uint8_t* data, uint32_t size)
{
    return duet::Guard([&] { return camera->link.Push(flags, ptsMicroseconds, data, size); });
}

extern "C" DUET_MEDIA_API int32_t DuetCameraStop(DuetCamera* camera)
{
    const std::unique_ptr<DuetCamera> owned(camera);
    const HRESULT result = owned->device->Remove();
    const HRESULT shutdown = owned->device->Shutdown();
    return FAILED(result) ? result : shutdown;
}
