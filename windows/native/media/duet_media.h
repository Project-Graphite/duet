#pragma once

#include <stdint.h>
#include <wchar.h>

#ifdef DUET_MEDIA_EXPORTS
#define DUET_MEDIA_API __declspec(dllexport)
#else
#define DUET_MEDIA_API __declspec(dllimport)
#endif

#ifdef __cplusplus
extern "C" {
#endif

typedef struct DuetVideo DuetVideo;
typedef struct DuetAudio DuetAudio;
typedef struct DuetCamera DuetCamera;

enum {
    DUET_PACKET_CODEC_CONFIG = 1,
    DUET_PACKET_KEY_FRAME = 2
};

enum {
    DUET_VIDEO_SHOW_INACTIVE = 1
};

enum {
    DUET_VIDEO_POINTER_DOWN = 1,
    DUET_VIDEO_POINTER_UP = 2,
    DUET_VIDEO_POINTER_MOVE = 3,
    DUET_VIDEO_WHEEL = 4,
    DUET_VIDEO_KEY_DOWN = 5,
    DUET_VIDEO_KEY_UP = 6,
    DUET_VIDEO_CHARACTER = 7,
    DUET_VIDEO_CLOSE = 8,
    DUET_VIDEO_KEY_FRAME_NEEDED = 9
};

enum {
    DUET_MODIFIER_SHIFT = 1,
    DUET_MODIFIER_CONTROL = 2,
    DUET_MODIFIER_ALT = 4
};

enum {
    DUET_CAMERA_OPENED = 1,
    DUET_CAMERA_CLOSED = 2,
    DUET_CAMERA_KEY_FRAME_NEEDED = 3
};

typedef struct DuetVideoEvent {
    int32_t kind;
    int32_t code;
    float x;
    float y;
    uint32_t modifiers;
} DuetVideoEvent;

typedef struct DuetLatency {
    double lastMilliseconds;
    double averageMilliseconds;
    double maximumMilliseconds;
    uint64_t count;
    uint64_t dropped;
    uint64_t padded;
} DuetLatency;

typedef void (*DuetVideoCallback)(void* context, const DuetVideoEvent* event);
typedef void (*DuetCameraCallback)(void* context, int32_t kind, uint32_t client, uint32_t width, uint32_t height);

DUET_MEDIA_API int32_t DuetVideoCreate(const wchar_t* title, int32_t width, int32_t height, uint32_t flags, DuetVideoCallback callback, void* context,
    DuetVideo** video);
DUET_MEDIA_API int32_t DuetVideoPush(DuetVideo* video, uint8_t flags, int64_t ptsMicroseconds, const uint8_t* data, uint32_t size);
DUET_MEDIA_API int32_t DuetVideoGetLatency(DuetVideo* video, DuetLatency* latency);
DUET_MEDIA_API void DuetVideoDestroy(DuetVideo* video);

DUET_MEDIA_API int32_t DuetAudioOpen(DuetAudio** audio);
DUET_MEDIA_API int32_t DuetAudioPush(DuetAudio* audio, const uint8_t* data, uint32_t size);
DUET_MEDIA_API int32_t DuetAudioGetLatency(DuetAudio* audio, DuetLatency* latency);
DUET_MEDIA_API void DuetAudioClose(DuetAudio* audio);

DUET_MEDIA_API int32_t DuetCameraStart(const wchar_t* friendlyName, DuetCameraCallback callback, void* context, DuetCamera** camera);
DUET_MEDIA_API int32_t DuetCameraPush(DuetCamera* camera, uint8_t flags, int64_t ptsMicroseconds, const uint8_t* data, uint32_t size);
DUET_MEDIA_API int32_t DuetCameraStop(DuetCamera* camera);

#ifdef __cplusplus
}
#endif
