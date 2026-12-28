/*
 * Thin C shim over miniaudio for spike (c). It only opens devices; the real-time callbacks are
 * Rust functions (src/audio.rs), passed in as function pointers. Rust has no GC, so unlike (b)
 * there's no reason to keep the audio thread out of the main language.
 *
 * The shim never opens the default device: either miniaudio's null backend, or a playback device
 * whose id or name matches exactly.
 */
#define MINIAUDIO_IMPLEMENTATION
#define MA_NO_DECODING
#define MA_NO_ENCODING
#define MA_NO_GENERATION
#define MA_NO_RESOURCE_MANAGER
#define MA_NO_NODE_GRAPH
#define MA_NO_ENGINE
#include "miniaudio.h"

#include <stdint.h>
#include <stdlib.h>
#include <string.h>

typedef void (*snt_playback_fn)(void* user, float* out, uint32_t frames);
typedef void (*snt_capture_fn)(void* user, const float* in, uint32_t frames);

typedef struct snt_dev {
    ma_context context;
    ma_device playback;
    ma_device capture;
    int hasCapture;
    char playbackName[256];
    char captureName[256];
    snt_playback_fn onPlayback;
    snt_capture_fn onCapture;
    void* user;
} snt_dev;

static void playback_cb(ma_device* dev, void* out, const void* in, ma_uint32 frameCount)
{
    snt_dev* d = (snt_dev*)dev->pUserData;
    (void)in;
    d->onPlayback(d->user, (float*)out, frameCount);
}

static void capture_cb(ma_device* dev, void* out, const void* in, ma_uint32 frameCount)
{
    snt_dev* d = (snt_dev*)dev->pUserData;
    (void)out;
    d->onCapture(d->user, (const float*)in, frameCount);
}

static int find_device(ma_context* ctx, ma_device_type type, const char* match, ma_device_id* outId, char* outName)
{
    ma_device_info *pb, *cap, *list;
    ma_uint32 pbCount, capCount, count;
    if (ma_context_get_devices(ctx, &pb, &pbCount, &cap, &capCount) != MA_SUCCESS) return 0;
    list = type == ma_device_type_playback ? pb : cap;
    count = type == ma_device_type_playback ? pbCount : capCount;
    for (ma_uint32 i = 0; i < count; i++) {
        const char* id = ctx->backend == ma_backend_pulseaudio ? list[i].id.pulse : list[i].name;
        if (strcmp(id, match) == 0 || strcmp(list[i].name, match) == 0) {
            *outId = list[i].id;
            strncpy(outName, id, 255);
            return 1;
        }
    }
    return 0;
}

/* Returns NULL and sets *err on failure. Stereo f32 playback, mono f32 capture. */
snt_dev* snt_open(int useNull, const char* playbackName, const char* captureName, uint32_t sampleRate,
                  uint32_t periodFrames, snt_playback_fn onPlayback, snt_capture_fn onCapture, void* user, int* err)
{
    snt_dev* d = (snt_dev*)calloc(1, sizeof(snt_dev));
    ma_backend nullBackend[] = { ma_backend_null };
    ma_backend realBackends[] = { ma_backend_pulseaudio, ma_backend_wasapi, ma_backend_coreaudio };
    ma_device_id pbId, capId;
    ma_result r;
    *err = 0;
    d->onPlayback = onPlayback;
    d->onCapture = onCapture;
    d->user = user;

    if (useNull) r = ma_context_init(nullBackend, 1, NULL, &d->context);
    else r = ma_context_init(realBackends, 3, NULL, &d->context);
    if (r != MA_SUCCESS) { *err = 1000 - (int)r; free(d); return NULL; }

    ma_device_config cfg = ma_device_config_init(ma_device_type_playback);
    cfg.playback.format = ma_format_f32;
    cfg.playback.channels = 2;
    cfg.sampleRate = sampleRate;
    cfg.periodSizeInFrames = periodFrames;
    cfg.dataCallback = playback_cb;
    cfg.pUserData = d;
    cfg.noPreSilencedOutputBuffer = MA_TRUE;

    if (!useNull) {
        if (playbackName == NULL || !find_device(&d->context, ma_device_type_playback, playbackName, &pbId, d->playbackName)) {
            *err = 2; ma_context_uninit(&d->context); free(d); return NULL;
        }
        cfg.playback.pDeviceID = &pbId;
    } else {
        strcpy(d->playbackName, "miniaudio null backend");
    }
    r = ma_device_init(&d->context, &cfg, &d->playback);
    if (r != MA_SUCCESS) { *err = 3000 - (int)r; ma_context_uninit(&d->context); free(d); return NULL; }

    if (!useNull && captureName != NULL && find_device(&d->context, ma_device_type_capture, captureName, &capId, d->captureName)) {
        ma_device_config cc = ma_device_config_init(ma_device_type_capture);
        cc.capture.format = ma_format_f32;
        cc.capture.channels = 1;
        cc.capture.pDeviceID = &capId;
        cc.sampleRate = sampleRate;
        cc.periodSizeInFrames = periodFrames;
        cc.dataCallback = capture_cb;
        cc.pUserData = d;
        if (ma_device_init(&d->context, &cc, &d->capture) == MA_SUCCESS) d->hasCapture = 1;
    }
    return d;
}

int snt_start(snt_dev* d)
{
    if (ma_device_start(&d->playback) != MA_SUCCESS) return 0;
    if (d->hasCapture && !ma_device_is_started(&d->capture) && ma_device_start(&d->capture) != MA_SUCCESS) return 0;
    return 1;
}

/* Stops playback only; returns once the callback is no longer running. */
void snt_stop_playback(snt_dev* d) { ma_device_stop(&d->playback); }

void snt_close(snt_dev* d)
{
    if (d == NULL) return;
    if (d->hasCapture) ma_device_uninit(&d->capture);
    ma_device_uninit(&d->playback);
    ma_context_uninit(&d->context);
    free(d);
}

const char* snt_backend(snt_dev* d) { return ma_get_backend_name(d->context.backend); }
const char* snt_playback_name(snt_dev* d) { return d->playbackName; }
const char* snt_capture_name(snt_dev* d) { return d->hasCapture ? d->captureName : NULL; }
uint32_t snt_sample_rate(snt_dev* d) { return d->playback.sampleRate; }
uint32_t snt_period_frames(snt_dev* d) { return d->playback.playback.internalPeriodSizeInFrames; }
uint32_t snt_periods(snt_dev* d) { return d->playback.playback.internalPeriods; }
const char* snt_ma_version(void) { return ma_version_string(); }
