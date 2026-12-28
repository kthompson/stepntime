using System.Runtime.InteropServices;

namespace SpikeB;

/// <summary>P/Invoke for native/snt_audio.c. Clock calls are lock-free and safe from any thread.</summary>
static unsafe partial class SntAudio
{
    const string Lib = "snt_audio";

    [LibraryImport(Lib), SuppressGCTransition] public static partial ulong snt_now_ns();
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    public static partial IntPtr snt_audio_create(int useNull, string? playbackName, string? captureName, uint sampleRate, uint periodFrames, out int err);
    [LibraryImport(Lib)] public static partial int snt_audio_start(IntPtr a);
    [LibraryImport(Lib)] public static partial void snt_audio_destroy(IntPtr a);
    [LibraryImport(Lib)] public static partial IntPtr snt_audio_backend(IntPtr a);
    [LibraryImport(Lib)] public static partial IntPtr snt_audio_playback_name(IntPtr a);
    [LibraryImport(Lib)] public static partial IntPtr snt_audio_capture_name(IntPtr a);
    [LibraryImport(Lib)] public static partial uint snt_audio_sample_rate(IntPtr a);
    [LibraryImport(Lib)] public static partial uint snt_audio_period_frames(IntPtr a);
    [LibraryImport(Lib)] public static partial uint snt_audio_periods(IntPtr a);
    [LibraryImport(Lib)] public static partial uint snt_audio_last_callback_frames(IntPtr a);
    [LibraryImport(Lib)] public static partial IntPtr snt_miniaudio_version();
    [LibraryImport(Lib)] public static partial void snt_audio_play(IntPtr a, float* pcm, ulong frames);
    [LibraryImport(Lib)] public static partial void snt_audio_silence(IntPtr a);
    [LibraryImport(Lib), SuppressGCTransition] public static partial double snt_audio_position(IntPtr a, ulong hostNs);
    [LibraryImport(Lib), SuppressGCTransition] public static partial ulong snt_audio_frames_played(IntPtr a);
    [LibraryImport(Lib)] public static partial ulong snt_audio_click(IntPtr a);
    [LibraryImport(Lib), SuppressGCTransition] public static partial ulong snt_audio_click_detected(IntPtr a);

    public static string? Str(IntPtr p) => p == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(p);
}

/// <summary>Xlib and XTest, used by the Linux injector (the harness runs under Xvfb).</summary>
static partial class X11
{
    [LibraryImport("libX11.so.6")] public static partial IntPtr XOpenDisplay(IntPtr name);
    [LibraryImport("libX11.so.6")] public static partial int XCloseDisplay(IntPtr dpy);
    [LibraryImport("libX11.so.6")] public static partial byte XKeysymToKeycode(IntPtr dpy, nuint keysym);
    [LibraryImport("libX11.so.6")] public static partial int XFlush(IntPtr dpy);
    [LibraryImport("libX11.so.6")] public static partial int XSync(IntPtr dpy, int discard);
    [LibraryImport("libX11.so.6")] public static partial int XSetInputFocus(IntPtr dpy, nuint window, int revertTo, nuint time);
    [LibraryImport("libXtst.so.6")] public static partial int XTestFakeKeyEvent(IntPtr dpy, uint keycode, int isPress, nuint delay);

    public const nuint XK_Left = 0xff51, XK_Up = 0xff52, XK_Right = 0xff53, XK_Down = 0xff54;
}
