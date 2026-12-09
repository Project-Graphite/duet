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
typedef struct DuetDesktopCapture DuetDesktopCapture;
typedef struct DuetEncoder DuetEncoder;
typedef struct DuetAudioCapture DuetAudioCapture;
typedef struct DuetAacEncoder DuetAacEncoder;
typedef struct DuetAacDecoder DuetAacDecoder;

enum {
    DUET_PACKET_CODEC_CONFIG = 1,
    DUET_PACKET_KEY_FRAME = 2,
    DUET_PACKET_CURSOR_SHAPE = 8
};

enum {
    DUET_DESKTOP_SECURE = 1
};

enum {
    DUET_DESKTOP_MAX_MONITORS = 8
};

enum {
    DUET_VIDEO_SHOW_INACTIVE = 1,
    DUET_VIDEO_HIDDEN = 2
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
    DUET_VIDEO_KEY_FRAME_NEEDED = 9,
    DUET_VIDEO_HORIZONTAL_WHEEL = 10,
    DUET_VIDEO_POINTER_CANCEL = 11,
    DUET_VIDEO_SNAPSHOT_REQUESTED = 12,
    DUET_VIDEO_RECORD_REQUESTED = 13,
    DUET_VIDEO_RECORDING_ENDED = 14
};

enum {
    DUET_POINTER_LEFT = 0,
    DUET_POINTER_RIGHT = 1,
    DUET_POINTER_MIDDLE = 2
};

enum {
    DUET_MODIFIER_SHIFT = 1,
    DUET_MODIFIER_CONTROL = 2,
    DUET_MODIFIER_ALT = 4
};

enum {
    DUET_AUDIO_MUTED = 1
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

typedef struct DuetDesktopMonitor {
    void* handle;
    int32_t left, top, right, bottom;
    int32_t primary, refresh, rotation;
    wchar_t device[32];
} DuetDesktopMonitor;

typedef void (*DuetDesktopMonitorCallback)(const DuetDesktopMonitor* monitor);
typedef int32_t (*DuetDesktopPacketCallback)(uint8_t flags, int64_t ptsMicroseconds, const uint8_t* data, int32_t size);
typedef void (*DuetDesktopEndedCallback)(int32_t reason, int32_t result);

DUET_MEDIA_API int32_t DuetDesktopMonitors(DuetDesktopMonitorCallback callback);
DUET_MEDIA_API int32_t DuetDesktopStatus(const DuetDesktopMonitor* monitor);
DUET_MEDIA_API int32_t DuetDesktopStart(const DuetDesktopMonitor* monitors, int32_t count, int32_t width, int32_t height, int32_t fps, int32_t bitrate,
    uint32_t flags, DuetDesktopPacketCallback packet, DuetDesktopEndedCallback ended, DuetDesktopCapture** capture);
DUET_MEDIA_API void DuetDesktopKeyFrame(DuetDesktopCapture* capture);
DUET_MEDIA_API void DuetDesktopLocalCursor(DuetDesktopCapture* capture, int32_t local);
DUET_MEDIA_API void DuetDesktopStop(DuetDesktopCapture* capture);

DUET_MEDIA_API int32_t DuetEncoderOpen(int32_t width, int32_t height, int32_t fps, int32_t bitrate, DuetEncoder** encoder);
DUET_MEDIA_API int32_t DuetEncoderEncode(DuetEncoder* encoder, const uint8_t* nv12, int32_t size, int64_t ptsMicroseconds, DuetDesktopPacketCallback packet);
DUET_MEDIA_API void DuetEncoderKeyFrame(DuetEncoder* encoder);
DUET_MEDIA_API void DuetEncoderClose(DuetEncoder* encoder);

typedef struct DuetLatency {
    double lastMilliseconds;
    double averageMilliseconds;
    double maximumMilliseconds;
    uint64_t count;
    uint64_t dropped;
    uint64_t padded;
} DuetLatency;

typedef void (*DuetVideoCallback)(void* context, const DuetVideoEvent* event);
typedef void (*DuetCameraCallback)(void* context, int32_t kind, uint32_t client, uint32_t width, uint32_t height, uint32_t fps);

DUET_MEDIA_API int32_t DuetVideoCreate(const wchar_t* title, int32_t width, int32_t height, uint32_t flags, DuetVideoCallback callback, void* context,
    DuetVideo** video);
DUET_MEDIA_API int32_t DuetVideoPush(DuetVideo* video, uint8_t flags, int64_t ptsMicroseconds, const uint8_t* data, uint32_t size);
DUET_MEDIA_API int32_t DuetVideoSetTitle(DuetVideo* video, const wchar_t* title);
DUET_MEDIA_API int32_t DuetVideoSnapshot(DuetVideo* video, uint32_t* width, uint32_t* height, uint8_t** pixels);
DUET_MEDIA_API int32_t DuetVideoRecord(DuetVideo* video, const wchar_t* path);
DUET_MEDIA_API void* DuetVideoGetWindow(DuetVideo* video);
DUET_MEDIA_API int32_t DuetVideoGetLatency(DuetVideo* video, DuetLatency* latency);
DUET_MEDIA_API void DuetVideoDestroy(DuetVideo* video);

DUET_MEDIA_API int32_t DuetAudioOpen(uint32_t flags, DuetAudio** audio);
DUET_MEDIA_API int32_t DuetAudioPush(DuetAudio* audio, const uint8_t* data, uint32_t size);
DUET_MEDIA_API int32_t DuetAudioSetProcessVolume(uint32_t pid, float volume);
DUET_MEDIA_API int32_t DuetAudioGetLatency(DuetAudio* audio, DuetLatency* latency);
DUET_MEDIA_API void DuetAudioClose(DuetAudio* audio);

enum {
    DUET_AUDIO_CAPTURE_SYNTHETIC = 2,
    DUET_AUDIO_CAPTURE_MUTE_LOCAL = 4
};

typedef int32_t (*DuetAudioPacketCallback)(uint8_t flags, int64_t ptsMicroseconds, const uint8_t* data, int32_t size);
typedef void (*DuetAudioEndedCallback)(int32_t reason, int32_t result);

DUET_MEDIA_API int32_t DuetAudioCaptureStart(uint32_t flags, int32_t bitrate,
    DuetAudioPacketCallback packet, DuetAudioEndedCallback ended, DuetAudioCapture** capture);
DUET_MEDIA_API void DuetAudioCaptureStop(DuetAudioCapture* capture);

DUET_MEDIA_API int32_t DuetAacEncoderOpen(int32_t sampleRate, int32_t channels, int32_t bitrate, DuetAacEncoder** encoder);
DUET_MEDIA_API int32_t DuetAacEncoderEncode(DuetAacEncoder* encoder, const uint8_t* pcm, int32_t size, int64_t ptsMicroseconds,
    DuetAudioPacketCallback packet);
DUET_MEDIA_API void DuetAacEncoderClose(DuetAacEncoder* encoder);

DUET_MEDIA_API int32_t DuetAacDecoderOpen(int32_t sampleRate, int32_t channels, const uint8_t* config, int32_t configSize,
    DuetAacDecoder** decoder);
DUET_MEDIA_API int32_t DuetAacDecoderDecode(DuetAacDecoder* decoder, const uint8_t* data, int32_t size, int64_t ptsMicroseconds,
    DuetAudioPacketCallback pcm);
DUET_MEDIA_API void DuetAacDecoderClose(DuetAacDecoder* decoder);

DUET_MEDIA_API int32_t DuetCameraStart(const wchar_t* friendlyName, DuetCameraCallback callback, void* context, DuetCamera** camera);
DUET_MEDIA_API int32_t DuetCameraPush(DuetCamera* camera, uint8_t flags, int64_t ptsMicroseconds, const uint8_t* data, uint32_t size);
DUET_MEDIA_API int32_t DuetCameraStop(DuetCamera* camera);

#ifdef __cplusplus
}
#endif
