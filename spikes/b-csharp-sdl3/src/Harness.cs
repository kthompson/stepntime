using System.Diagnostics.Tracing;
using System.Runtime.InteropServices;

namespace SpikeB;

/// <summary>Host time: the OS monotonic clock (CLOCK_MONOTONIC / QPC / mach), via the native glue.</summary>
static class Host
{
    public static ulong StartAbs;
    public static void Init() => StartAbs = SntAudio.snt_now_ns();
    public static ulong Abs => SntAudio.snt_now_ns();
    public static long ToRel(ulong abs) => (long)(abs - StartAbs);
}

/// <summary>
/// Audio time from the miniaudio playback position. The playback callback (native glue) observes the
/// frames handed to the device once per buffer and publishes a smoothed line of position against
/// host time; this evaluates it at any host time. Monotonic across threads.
/// </summary>
sealed class AudioClock(IntPtr device)
{
    long _lastBits = BitConverter.DoubleToInt64Bits(double.NegativeInfinity);

    public void Reset() => Interlocked.Exchange(ref _lastBits, BitConverter.DoubleToInt64Bits(double.NegativeInfinity));

    /// <summary>Position at a host time, without the monotonic guard (for judging past timestamps).</summary>
    public double Raw(ulong hostAbs) => SntAudio.snt_audio_position(device, hostAbs);

    public double At(ulong hostAbs)
    {
        double t = SntAudio.snt_audio_position(device, hostAbs);
        while (true)
        {
            long old = Interlocked.Read(ref _lastBits);
            double last = BitConverter.Int64BitsToDouble(old);
            if (t <= last) return last;
            if (Interlocked.CompareExchange(ref _lastBits, BitConverter.DoubleToInt64Bits(t), old) == old) return t;
        }
    }

    public double Now() => At(Host.Abs);
}

/// <summary>Collects GC pauses (SuspendEEBegin to RestartEEEnd) from the runtime's event source.</summary>
sealed class GcMonitor : EventListener
{
    public readonly record struct Pause(long StartNs, double DurationMs, int Generation);
    readonly List<Pause> _pauses = new(256);
    DateTime _suspendAt;
    int _gen = -1;
    // Maps EventSource timestamps (UTC DateTime) onto host time.
    readonly DateTime _utc0 = DateTime.UtcNow;
    readonly ulong _host0 = Host.Abs;

    protected override void OnEventSourceCreated(EventSource source)
    {
        if (source.Name == "Microsoft-Windows-DotNETRuntime")
            EnableEvents(source, EventLevel.Informational, (EventKeywords)0x1);
    }

    protected override void OnEventWritten(EventWrittenEventArgs e)
    {
        switch (e.EventName)
        {
            case "GCStart_V2":
                _gen = Convert.ToInt32(e.Payload![e.PayloadNames!.IndexOf("Depth")]);
                break;
            case "GCSuspendEEBegin_V1":
                _suspendAt = e.TimeStamp;
                break;
            case "GCRestartEEEnd_V1":
                if (_suspendAt == default) break;
                var start = (long)((_suspendAt - _utc0).TotalMilliseconds * 1e6) + Host.ToRel(_host0);
                lock (_pauses) _pauses.Add(new Pause(start, (e.TimeStamp - _suspendAt).TotalMilliseconds, _gen));
                _suspendAt = default;
                _gen = -1;
                break;
        }
    }

    public List<Pause> Between(long fromNs, long toNs)
    {
        lock (_pauses) return _pauses.Where(p => p.StartNs >= fromNs && p.StartNs <= toNs).ToList();
    }

    public int Total { get { lock (_pauses) return _pauses.Count; } }
}

/// <summary>
/// Injects key presses into the X server with XTest at each note's audio time. Runs on its own
/// thread with its own X connection. Under Xvfb this is the OS input stack the game sees.
/// </summary>
sealed class Injector
{
    readonly AudioClock _clock;
    readonly double[] _targets;
    readonly IntPtr _dpy;
    readonly uint[] _keycodes = new uint[4];
    public readonly long[] InjectedNs;
    Thread? _thread;
    public volatile bool Stop;

    public Injector(AudioClock clock, double[] targets, nuint focusWindow)
    {
        _clock = clock;
        _targets = targets;
        InjectedNs = new long[targets.Length];
        _dpy = X11.XOpenDisplay(IntPtr.Zero);
        if (_dpy == IntPtr.Zero) throw new InvalidOperationException("XOpenDisplay failed (is DISPLAY set?)");
        nuint[] syms = [X11.XK_Left, X11.XK_Down, X11.XK_Up, X11.XK_Right];
        for (int i = 0; i < 4; i++) _keycodes[i] = X11.XKeysymToKeycode(_dpy, syms[i]);
        X11.XSetInputFocus(_dpy, focusWindow, 2, 0);
        X11.XSync(_dpy, 0);
    }

    public uint KeycodeForLane(int lane) => _keycodes[lane];

    public void Start()
    {
        _thread = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "injector" };
        _thread.Start();
    }

    public void Join() => _thread?.Join();

    void Run()
    {
        for (int i = 0; i < _targets.Length && !Stop; i++)
        {
            double target = _targets[i];
            while (!Stop)
            {
                double rem = target - _clock.Now();
                if (rem <= 0) break;
                if (rem > 0.003) Thread.Sleep((int)Math.Max(1, (rem - 0.002) * 1000));
                // else busy-wait the last 2 ms
            }
            uint kc = _keycodes[i % 4];
            InjectedNs[i] = Host.ToRel(Host.Abs);
            X11.XTestFakeKeyEvent(_dpy, kc, 1, 0);
            X11.XFlush(_dpy);
            Thread.Sleep(30);
            X11.XTestFakeKeyEvent(_dpy, kc, 0, 0);
            X11.XFlush(_dpy);
        }
        X11.XCloseDisplay(_dpy);
    }
}

/// <summary>
/// Captures the X server timestamp of each KeyPress before SDL translates it. SDL3's X11 backend
/// stamps key events with SDL_GetTicksNS() at pump time, not the X event time, so the hook is how
/// this prototype gets an OS timestamp on Linux.
/// </summary>
static unsafe class X11Hook
{
    const int KeyPress = 2;
    // XKeyEvent on LP64: time at offset 56, keycode at offset 84.
    const int TimeOffset = 56, KeycodeOffset = 84;

    static readonly uint[] _keycode = new uint[64];
    static readonly uint[] _time = new uint[64];
    static int _head, _count;
    public static int Seen;

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    public static SDL.SDLBool Hook(IntPtr userdata, IntPtr xevent)
    {
        var p = (byte*)xevent;
        if (*(int*)p == KeyPress)
        {
            int idx = (_head + _count) & 63;
            _keycode[idx] = *(uint*)(p + KeycodeOffset);
            _time[idx] = (uint)*(ulong*)(p + TimeOffset);
            if (_count < 64) _count++; else _head = (_head + 1) & 63;
            Seen++;
        }
        return true;
    }

    /// <summary>Removes and returns the X time (ms) of the oldest pending KeyPress for this keycode.</summary>
    public static bool TryTake(uint keycode, out uint xtime)
    {
        for (int k = 0; k < _count; k++)
        {
            int idx = (_head + k) & 63;
            if (_keycode[idx] != keycode) continue;
            xtime = _time[idx];
            // Compact: shift later entries down.
            for (int j = k; j < _count - 1; j++)
            {
                int a = (_head + j) & 63, b = (_head + j + 1) & 63;
                _keycode[a] = _keycode[b];
                _time[a] = _time[b];
            }
            _count--;
            return true;
        }
        xtime = 0;
        return false;
    }

    /// <summary>X server time is CLOCK_MONOTONIC in ms, truncated to 32 bits. Converts it to host ns.</summary>
    public static ulong ToHostAbs(uint xtime, ulong nowAbs)
    {
        ulong nowMs = nowAbs / 1_000_000;
        uint back = (uint)nowMs - xtime;
        return (nowMs - back) * 1_000_000;
    }
}
