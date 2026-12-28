/*
 * Thin C glue over miniaudio for spike (b). The real-time callbacks live here so the
 * audio thread never enters the managed runtime (no GC suspension of the audio thread).
 *
 * Threading: create/destroy/play/stop from one thread. Clock and click functions are
 * lock-free (atomics) and may be called from any thread.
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
#include <string.h>
#include <math.h>

#if defined(_WIN32)
#include <windows.h>
#define SNT_API __declspec(dllexport)
#else
#define SNT_API __attribute__((visibility("default")))
#include <time.h>
#endif

SNT_API uint64_t snt_now_ns(void)
{
#if defined(_WIN32)
    static LARGE_INTEGER freq;
    LARGE_INTEGER now;
    if (freq.QuadPart == 0) QueryPerformanceFrequency(&freq);
    QueryPerformanceCounter(&now);
    return (uint64_t)((double)now.QuadPart * 1e9 / (double)freq.QuadPart);
#elif defined(__APPLE__)
    return clock_gettime_nsec_np(CLOCK_UPTIME_RAW);
#else
    struct timespec ts;
    clock_gettime(CLOCK_MONOTONIC, &ts);
    return (uint64_t)ts.tv_sec * 1000000000ull + (uint64_t)ts.tv_nsec;
#endif
}

typedef struct snt_audio {
    ma_context context;
    ma_device playback;
    ma_device capture;
    int hasCapture;
    char playbackName[256];
    char captureName[256];

    /* Song buffer (interleaved stereo float, owned by the caller and pinned). */
    const float* volatile pcm;
    volatile uint64_t pcmFrames;

    /*
     * Clock, published by the playback callback under a seqlock: position = refFrames + rate *
     * (host - refHostNs) * sampleRate. The callback observes (host time, frames handed to the
     * device) once per buffer and a first-order loop pulls the line towards it, which filters out
     * callback wake-up jitter. rate is 1 while playing and 0 while stopped.
     */
    volatile uint64_t refHostNs;
    volatile double refFrames;
    volatile double rate;
    volatile uint32_t clockSeq;
    int clockLocked;
    uint64_t framesPlayed;
    uint32_t lastPeriodFrames;
    volatile double lastErrorFrames;

    /* Loopback click. */
    volatile int32_t clickRequested;
    uint32_t clickPos;
    volatile int32_t captureArmed;
    volatile uint64_t captureDetectNs;
} snt_audio;

#define SNT_CLICK_FRAMES 480 /* 10 ms at 48 kHz */

static void playback_cb(ma_device* dev, void* out, const void* in, ma_uint32 frameCount)
{
    snt_audio* a = (snt_audio*)dev->pUserData;
    float* o = (float*)out;
    uint64_t now = snt_now_ns();
    (void)in;

    /* Observe the position of this buffer's first frame and update the published clock line. */
    {
        double observed = (double)a->framesPlayed;
        double newRef, newRate = 1.0;
        uint64_t newHost = now;
        if (a->pcm == NULL) { newRef = observed; newRate = 0.0; a->clockLocked = 0; }
        else if (!a->clockLocked) { newRef = observed; a->clockLocked = 1; }
        else {
            double predicted = a->refFrames + a->rate * (double)(int64_t)(now - a->refHostNs) * 1e-9 * dev->sampleRate;
            double err = observed - predicted;
            a->lastErrorFrames = err;
            if (fabs(err) > 0.05 * dev->sampleRate) newRef = observed; /* > 50 ms off: resync */
            else newRef = predicted + err / (a->clockLocked < 200 ? 8.0 : 64.0); /* fast pull-in, then slow */
            if (a->clockLocked < 200) a->clockLocked++;
        }
        a->clockSeq++;
        ma_atomic_thread_fence(ma_atomic_memory_order_seq_cst);
        a->refHostNs = newHost;
        a->refFrames = newRef;
        a->rate = newRate;
        ma_atomic_thread_fence(ma_atomic_memory_order_seq_cst);
        a->clockSeq++;
    }
    a->lastPeriodFrames = frameCount;

    const float* pcm = a->pcm;
    uint64_t total = a->pcmFrames;
    for (ma_uint32 i = 0; i < frameCount; i++) {
        float l = 0.0f, r = 0.0f;
        if (pcm != NULL && a->framesPlayed < total) {
            l = pcm[a->framesPlayed * 2];
            r = pcm[a->framesPlayed * 2 + 1];
            a->framesPlayed++;
        } else if (pcm != NULL) {
            a->framesPlayed++;
        }
        if (a->clickPos == 0 && ma_atomic_exchange_32(&a->clickRequested, 0)) a->clickPos = 1;
        if (a->clickPos > 0) {
            float s = (float)sin(2.0 * 3.14159265358979 * 1000.0 * (double)(a->clickPos - 1) / (double)dev->sampleRate) * 0.8f;
            l = r = s;
            if (++a->clickPos > SNT_CLICK_FRAMES) a->clickPos = 0;
        }
        o[i * 2] = l;
        o[i * 2 + 1] = r;
    }
}

static void capture_cb(ma_device* dev, void* out, const void* in, ma_uint32 frameCount)
{
    snt_audio* a = (snt_audio*)dev->pUserData;
    const float* s = (const float*)in;
    uint64_t now = snt_now_ns();
    (void)out;
    if (!a->captureArmed) return;
    for (ma_uint32 i = 0; i < frameCount; i++) {
        if (fabsf(s[i * dev->capture.channels]) > 0.2f) {
            /* The callback runs just after the last frame of the buffer was captured. */
            uint64_t back = (uint64_t)((double)(frameCount - i) * 1e9 / (double)dev->sampleRate);
            a->captureDetectNs = now - back;
            a->captureArmed = 0;
            return;
        }
    }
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
            strncpy(outName, ctx->backend == ma_backend_pulseaudio ? id : list[i].name, 255);
            return 1;
        }
    }
    return 0;
}

/*
 * useNull: 1 selects miniaudio's null backend (no device, nothing audible).
 * playbackName: required when useNull is 0. The device must match exactly; there is no
 * fallback to the default device, so audio can't leak to real speakers by accident.
 * captureName: optional loopback source (for example a null sink's monitor).
 * Returns NULL and sets *err on failure.
 */
SNT_API snt_audio* snt_audio_create(int useNull, const char* playbackName, const char* captureName,
                                    uint32_t sampleRate, uint32_t periodFrames, int* err)
{
    snt_audio* a = (snt_audio*)calloc(1, sizeof(snt_audio));
    ma_backend nullBackend[] = { ma_backend_null };
    ma_backend realBackends[] = { ma_backend_pulseaudio, ma_backend_wasapi, ma_backend_coreaudio };
    ma_device_id pbId, capId;
    ma_result r;
    *err = 0;

    if (useNull) r = ma_context_init(nullBackend, 1, NULL, &a->context);
    else r = ma_context_init(realBackends, 3, NULL, &a->context);
    if (r != MA_SUCCESS) { *err = 1000 + (int)r; free(a); return NULL; }

    ma_device_config cfg = ma_device_config_init(ma_device_type_playback);
    cfg.playback.format = ma_format_f32;
    cfg.playback.channels = 2;
    cfg.sampleRate = sampleRate;
    cfg.periodSizeInFrames = periodFrames;
    cfg.dataCallback = playback_cb;
    cfg.pUserData = a;
    cfg.noPreSilencedOutputBuffer = MA_TRUE;

    if (!useNull) {
        if (playbackName == NULL || !find_device(&a->context, ma_device_type_playback, playbackName, &pbId, a->playbackName)) {
            *err = 2; ma_context_uninit(&a->context); free(a); return NULL;
        }
        cfg.playback.pDeviceID = &pbId;
    } else {
        strcpy(a->playbackName, "miniaudio null backend");
    }
    r = ma_device_init(&a->context, &cfg, &a->playback);
    if (r != MA_SUCCESS) { *err = 3000 + (int)r; ma_context_uninit(&a->context); free(a); return NULL; }

    if (!useNull && captureName != NULL && find_device(&a->context, ma_device_type_capture, captureName, &capId, a->captureName)) {
        ma_device_config cc = ma_device_config_init(ma_device_type_capture);
        cc.capture.format = ma_format_f32;
        cc.capture.channels = 1;
        cc.capture.pDeviceID = &capId;
        cc.sampleRate = sampleRate;
        cc.periodSizeInFrames = periodFrames;
        cc.dataCallback = capture_cb;
        cc.pUserData = a;
        if (ma_device_init(&a->context, &cc, &a->capture) == MA_SUCCESS) a->hasCapture = 1;
    }
    return a;
}

SNT_API int snt_audio_start(snt_audio* a)
{
    if (ma_device_start(&a->playback) != MA_SUCCESS) return 0;
    if (a->hasCapture && ma_device_start(&a->capture) != MA_SUCCESS) return 0;
    return 1;
}

SNT_API void snt_audio_destroy(snt_audio* a)
{
    if (a == NULL) return;
    if (a->hasCapture) ma_device_uninit(&a->capture);
    ma_device_uninit(&a->playback);
    ma_context_uninit(&a->context);
    free(a);
}

SNT_API const char* snt_audio_backend(snt_audio* a) { return ma_get_backend_name(a->context.backend); }
SNT_API const char* snt_audio_playback_name(snt_audio* a) { return a->playbackName; }
SNT_API const char* snt_audio_capture_name(snt_audio* a) { return a->hasCapture ? a->captureName : NULL; }
SNT_API uint32_t snt_audio_sample_rate(snt_audio* a) { return a->playback.sampleRate; }
SNT_API uint32_t snt_audio_period_frames(snt_audio* a) { return a->playback.playback.internalPeriodSizeInFrames; }
SNT_API uint32_t snt_audio_periods(snt_audio* a) { return a->playback.playback.internalPeriods; }
SNT_API uint32_t snt_audio_last_callback_frames(snt_audio* a) { return a->lastPeriodFrames; }
SNT_API const char* snt_miniaudio_version(void) { return ma_version_string(); }

/* Starts playing an interleaved stereo float buffer from frame 0. The buffer must stay pinned. */
SNT_API void snt_audio_play(snt_audio* a, const float* pcm, uint64_t frames)
{
    ma_device_stop(&a->playback);
    a->pcm = NULL;
    a->pcmFrames = frames;
    a->framesPlayed = 0;
    a->clockLocked = 0;
    a->refHostNs = 0;
    a->refFrames = 0;
    a->rate = 0;
    a->pcm = pcm;
    ma_device_start(&a->playback);
}

SNT_API void snt_audio_silence(snt_audio* a)
{
    ma_device_stop(&a->playback);
    a->pcm = NULL;
    a->pcmFrames = 0;
    a->framesPlayed = 0;
    a->clockLocked = 0;
    a->refHostNs = 0;
    a->refFrames = 0;
    a->rate = 0;
    ma_device_start(&a->playback);
}

/* Playback position in seconds at the given host time (0 before the first callback). */
SNT_API double snt_audio_position(snt_audio* a, uint64_t hostNs)
{
    uint32_t s1, s2;
    uint64_t refHost;
    double refFrames, rate;
    do {
        s1 = a->clockSeq;
        ma_atomic_thread_fence(ma_atomic_memory_order_seq_cst);
        refHost = a->refHostNs;
        refFrames = a->refFrames;
        rate = a->rate;
        ma_atomic_thread_fence(ma_atomic_memory_order_seq_cst);
        s2 = a->clockSeq;
    } while (s1 != s2 || (s1 & 1));
    if (refHost == 0) return 0.0;
    double sr = (double)a->playback.sampleRate;
    return (refFrames + rate * (double)(int64_t)(hostNs - refHost) * 1e-9 * sr) / sr;
}

/* Raw position: frames handed to the device so far (for diagnostics). */
SNT_API uint64_t snt_audio_frames_played(snt_audio* a) { return a->framesPlayed; }
SNT_API double snt_audio_last_error_ms(snt_audio* a) { return a->lastErrorFrames * 1000.0 / (double)a->playback.sampleRate; }

/* Arms capture detection, then requests a click; returns the submission host time. */
SNT_API uint64_t snt_audio_click(snt_audio* a)
{
    a->captureDetectNs = 0;
    a->captureArmed = 1;
    uint64_t now = snt_now_ns();
    ma_atomic_exchange_32(&a->clickRequested, 1);
    return now;
}

/* Host time the click was captured, or 0 if not yet. */
SNT_API uint64_t snt_audio_click_detected(snt_audio* a) { return a->captureDetectNs; }
