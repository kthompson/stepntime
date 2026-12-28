using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Runtime.InteropServices;

namespace SpikeA;

/// Host time: the OS monotonic clock (Stopwatch = CLOCK_MONOTONIC / QPC / mach) in ns since harness start.
public static class HostClock
{
    private static readonly long start = Stopwatch.GetTimestamp();
    private static readonly double nsPerTick = 1e9 / Stopwatch.Frequency;

    public static long Ns() => (long)((Stopwatch.GetTimestamp() - start) * nsPerTick);

    public static void SpinUntil(long targetNs)
    {
        long remaining = targetNs - Ns();
        if (remaining > 3_000_000) Thread.Sleep(TimeSpan.FromTicks((remaining - 2_000_000) / 100));
        while (Ns() < targetNs) Thread.SpinWait(20);
    }
}

/// Collects .NET GC pauses (SuspendEE begin → RestartEE end) from the runtime's EventSource.
public sealed class GcMonitor : EventListener
{
    public readonly List<(long startNs, double durationMs, int generation)> Pauses = new();
    private long suspendNs = -1;
    private int lastGen;

    protected override void OnEventSourceCreated(EventSource source)
    {
        if (source.Name == "Microsoft-Windows-DotNETRuntime")
            EnableEvents(source, EventLevel.Informational, (EventKeywords)0x1); // GC keyword
    }

    protected override void OnEventWritten(EventWrittenEventArgs e)
    {
        switch (e.EventName)
        {
            case "GCStart_V2":
            case "GCStart_V1":
            case "GCStart":
                int i = e.PayloadNames?.IndexOf("Depth") ?? -1;
                if (i >= 0) lastGen = Convert.ToInt32(e.Payload![i]);
                break;
            case "GCSuspendEEBegin_V1":
            case "GCSuspendEEBegin":
                suspendNs = HostClock.Ns();
                break;
            case "GCRestartEEEnd_V1":
            case "GCRestartEEEnd":
                if (suspendNs >= 0)
                {
                    long now = HostClock.Ns();
                    lock (Pauses) Pauses.Add((suspendNs, (now - suspendNs) / 1e6, lastGen));
                    suspendNs = -1;
                }
                break;
        }
    }
}

/// Linux uinput virtual gamepad. It declares the usual gamepad buttons so udev and SDL classify it as a joystick,
/// but presses BTN_TRIGGER_HAPPY1–4 for lanes 0–3, which desktop apps and Steam ignore.
public sealed unsafe class UinputGamepad : IDisposable
{
    private const int O_WRONLY = 1, O_NONBLOCK = 0x800;
    private const ulong UI_SET_EVBIT = 0x40045564, UI_SET_KEYBIT = 0x40045565, UI_SET_ABSBIT = 0x40045567;
    private const ulong UI_DEV_SETUP = 0x405c5503, UI_ABS_SETUP = 0x401c5504, UI_DEV_CREATE = 0x5501, UI_DEV_DESTROY = 0x5502;
    private const ushort EV_SYN = 0, EV_KEY = 1, EV_ABS = 3;
    public static readonly ushort[] LaneButtons = { 0x2c0, 0x2c1, 0x2c2, 0x2c3 };
    public const string Name = "stepntime spike pad";
    private static readonly ushort[] extraButtons = { 0x130, 0x131, 0x133, 0x134, 0x136, 0x137, 0x13a, 0x13b, 0x13c, 0x13d, 0x13e };

    [DllImport("libc", SetLastError = true)] private static extern int open(string path, int flags);
    [DllImport("libc", SetLastError = true)] private static extern int ioctl(int fd, ulong req, int arg);
    [DllImport("libc", SetLastError = true)] private static extern int ioctl(int fd, ulong req, void* arg);
    [DllImport("libc", SetLastError = true)] private static extern nint write(int fd, void* buf, nint count);
    [DllImport("libc")] private static extern int close(int fd);

    [StructLayout(LayoutKind.Sequential)]
    private struct InputEvent { public long sec, usec; public ushort type, code; public int value; }

    private readonly int fd;

    public UinputGamepad()
    {
        fd = open("/dev/uinput", O_WRONLY | O_NONBLOCK);
        if (fd < 0) throw new IOException($"open /dev/uinput failed: errno {Marshal.GetLastWin32Error()}");
        check(ioctl(fd, UI_SET_EVBIT, EV_KEY));
        check(ioctl(fd, UI_SET_EVBIT, EV_ABS));
        foreach (ushort b in LaneButtons.Concat(extraButtons)) check(ioctl(fd, UI_SET_KEYBIT, b));
        for (ushort axis = 0; axis < 2; axis++)
        {
            check(ioctl(fd, UI_SET_ABSBIT, axis));
            byte* abs = stackalloc byte[28];
            new Span<byte>(abs, 28).Clear();
            *(ushort*)abs = axis;
            ((int*)(abs + 4))[1] = -32768; // minimum
            ((int*)(abs + 4))[2] = 32767; // maximum
            check(ioctl(fd, UI_ABS_SETUP, abs));
        }
        byte* setup = stackalloc byte[92];
        new Span<byte>(setup, 92).Clear();
        ((ushort*)setup)[0] = 0x03; // BUS_USB
        ((ushort*)setup)[1] = 0x1234;
        ((ushort*)setup)[2] = 0x5678;
        ((ushort*)setup)[3] = 1;
        System.Text.Encoding.ASCII.GetBytes(Name).CopyTo(new Span<byte>(setup + 8, 80));
        check(ioctl(fd, UI_DEV_SETUP, setup));
        check(ioctl(fd, UI_DEV_CREATE, 0));
    }

    public void Button(int lane, bool down)
    {
        var events = stackalloc InputEvent[2];
        events[0] = new InputEvent { type = EV_KEY, code = LaneButtons[lane], value = down ? 1 : 0 };
        events[1] = new InputEvent { type = EV_SYN };
        if (write(fd, events, sizeof(InputEvent) * 2) < 0) throw new IOException($"uinput write failed: errno {Marshal.GetLastWin32Error()}");
    }

    private static void check(int r)
    {
        if (r < 0) throw new IOException($"uinput ioctl failed: errno {Marshal.GetLastWin32Error()}");
    }

    public void Dispose()
    {
        ioctl(fd, UI_DEV_DESTROY, 0);
        close(fd);
    }
}

/// Refuses to play audio unless this process's output stream is on the sink named by SPIKE_REQUIRE_SINK,
/// so a harness run can never reach real speakers.
public static class SinkGuard
{
    public static void Check()
    {
        string? required = Environment.GetEnvironmentVariable("SPIKE_REQUIRE_SINK");
        if (required == null) return;
        string sinks = pactl("list short sinks");
        string? index = sinks.Split('\n').Select(l => l.Split('\t')).FirstOrDefault(c => c.Length > 1 && c[1] == required)?[0];
        if (index == null) throw new InvalidOperationException($"sink {required} doesn't exist");
        // PipeWire's ALSA plugin doesn't record a process id, so check every dotnet ALSA stream (fails closed).
        for (int attempt = 0; attempt < 50; attempt++)
        {
            var ours = pactl("list sink-inputs").Split("Sink Input #").Skip(1)
                                                .Where(b => b.Contains("application.name = \"PipeWire ALSA [dotnet]\""))
                                                .Select(b => b.Split('\n').First(l => l.Trim().StartsWith("Sink:")).Split(':')[1].Trim())
                                                .ToList();
            if (ours.Count > 0)
            {
                if (ours.All(s => s == index)) return;
                throw new InvalidOperationException($"audio is on sink {string.Join(",", ours)}, not {required} ({index}); refusing to play");
            }
            Thread.Sleep(100);
        }
        throw new InvalidOperationException("couldn't find this process's audio stream to check its sink");
    }

    private static string pactl(string args)
    {
        using var p = Process.Start(new ProcessStartInfo("pactl", args) { RedirectStandardOutput = true, UseShellExecute = false })!;
        string output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return output;
    }
}

/// Captures the default sink's monitor source with parec and maps sample indices to host time.
public sealed class MonitorCapture : IDisposable
{
    public const int Rate = 48000;
    private readonly Process proc;
    private readonly Thread reader;
    private readonly List<short> samples = new();
    private long bestOffsetNs = long.MaxValue; // min over chunks of (arrival − sample time): least-delayed chunk
    private volatile bool stop;

    public MonitorCapture()
    {
        proc = Process.Start(new ProcessStartInfo("parec", $"-d {Environment.GetEnvironmentVariable("SPIKE_MONITOR") ?? "@DEFAULT_MONITOR@"} --raw --format=s16le --rate={Rate} --channels=1 --latency-msec=2")
        {
            RedirectStandardOutput = true, UseShellExecute = false,
        }) ?? throw new IOException("parec failed to start");
        reader = new Thread(read) { IsBackground = true, Priority = ThreadPriority.Highest };
        reader.Start();
    }

    private void read()
    {
        var stream = proc.StandardOutput.BaseStream;
        var buf = new byte[256];
        int carry = -1;
        while (!stop)
        {
            int n = stream.Read(buf, 0, buf.Length);
            if (n <= 0) break;
            long now = HostClock.Ns();
            lock (samples)
            {
                int i = 0;
                if (carry >= 0) { samples.Add((short)(carry | (buf[0] << 8))); i = 1; carry = -1; }
                for (; i + 1 < n; i += 2) samples.Add((short)(buf[i] | (buf[i + 1] << 8)));
                if (i < n) carry = buf[i];
                long offset = now - (long)(samples.Count * 1e9 / Rate);
                if (offset < bestOffsetNs) bestOffsetNs = offset;
            }
        }
    }

    /// Host time of the first sample after <paramref name="afterNs"/> whose magnitude exceeds the threshold.
    public long? OnsetAfter(long afterNs, long withinNs, short threshold = 3000)
    {
        lock (samples)
        {
            long first = Math.Max(0, (long)((afterNs - bestOffsetNs) * Rate / 1e9));
            long last = Math.Min(samples.Count, (long)((afterNs + withinNs - bestOffsetNs) * Rate / 1e9));
            for (long i = first; i < last; i++)
                if (Math.Abs((int)samples[(int)i]) > threshold) return bestOffsetNs + (long)(i * 1e9 / Rate);
        }
        return null;
    }

    public void Dispose()
    {
        stop = true;
        try { proc.Kill(); } catch { }
        proc.Dispose();
    }
}
