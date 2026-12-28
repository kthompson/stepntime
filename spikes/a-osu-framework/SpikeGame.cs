using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ManagedBass;
using ManagedBass.Mix;
using osu.Framework;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Audio.Track;
using osu.Framework.Configuration;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Video;
using osu.Framework.Input.Events;
using osu.Framework.IO.Stores;
using osu.Framework.Platform;
using osu.Framework.Timing;
using osuTK;
using osuTK.Graphics;
using SDL;
using static SDL.SDL3;

namespace SpikeA;

public sealed record Press(string Phase, int Lane, long InjectedNs, long OsNs, long ReceivedNs, double TargetS, double JudgedS);

public sealed unsafe partial class SpikeGame : Game
{
    private const int noteCount = 160, calibrationNotes = 32;
    private static double noteTime(int i) => 2.0 + 0.5 * i;

    private readonly Options options;
    public readonly Results Results = new();

    private ITrackStore tracks = null!;
    private ISampleStore samples = null!;
    private Track? track;
    private Container playfield = null!;
    private Video? video;
    private readonly GcMonitor gc = new();

    // input bookkeeping
    private readonly ConcurrentQueue<(int lane, long injectedNs, double targetS, string phase)> pending = new();
    private readonly ConcurrentQueue<(long osNs, long receivedNs, double audioS)> sdlPresses = new();
    private readonly List<Press> presses = new();
        private volatile bool judging;
    public readonly List<long> PresentNs = new();
    private readonly List<(double audioS, double ptsS)> videoSamples = new();
    private double calibrationOffsetMs;

    public SpikeGame(Options options) => this.options = options;

    [BackgroundDependencyLoader]
    private void load(FrameworkConfigManager config)
    {
        config.SetValue(FrameworkSetting.FrameSync, options.FrameSync);
        var storage = new NativeStorage(options.Fixtures);
        var resources = new StorageBackedResourceStore(storage);
        tracks = Audio.GetTrackStore(resources);
        samples = Audio.GetSampleStore(resources);
        Add(playfield = new Container { RelativeSizeAxes = Axes.Both });
        Add(new PresentRecorder(this) { RelativeSizeAxes = Axes.Both });
    }

    protected override void LoadComplete()
    {
        base.LoadComplete();
        Host.MaximumInactiveHz = Host.MaximumUpdateHz;
        installSdlFilter();
        new Thread(() =>
        {
            try { runSession(); }
            catch (Exception e) { Results.Error = e.ToString(); Console.Error.WriteLine(e); }
            finally { Schedule(Exit); }
        }) { IsBackground = true, Name = "harness" }.Start();
    }

    // Update-thread frame time (Time.Current) mapped to host time. osu-framework stamps input with nothing finer than this.
    private long frameClockOffsetNs = long.MaxValue;

    protected override void Update()
    {
        base.Update();
        long offset = HostClock.Ns() - (long)(Time.Current * 1e6);
        if (offset < frameClockOffsetNs) frameClockOffsetNs = offset;
    }

    private long frameTimeNs => (long)(Time.Current * 1e6) + frameClockOffsetNs;

    // ---- SDL event filter shim: records the SDL (evdev) timestamp, then forwards to osu-framework's filter ----

    private static delegate* unmanaged[Cdecl]<IntPtr, SDL_Event*, SDLBool> originalFilter;
    private static IntPtr originalUserdata;
    private static SpikeGame? instance;

    private void installSdlFilter()
    {
        instance = this;
        delegate* unmanaged[Cdecl]<IntPtr, SDL_Event*, SDLBool> f;
        IntPtr u;
        SDL_GetEventFilter(&f, &u);
        originalFilter = f;
        originalUserdata = u;
        SDL_SetEventFilter(&filter, u);
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static SDLBool filter(IntPtr userdata, SDL_Event* e)
    {
        var type = (SDL_EventType)e->type;
        bool button = type == SDL_EventType.SDL_EVENT_JOYSTICK_BUTTON_DOWN || type == SDL_EventType.SDL_EVENT_JOYSTICK_BUTTON_UP;
        // ignore every other joystick on the machine, including other prototypes' virtual pads
        if (button && SDL_GetJoystickNameForID(e->jbutton.which) != UinputGamepad.Name)
            return false;
        if (type == SDL_EventType.SDL_EVENT_JOYSTICK_BUTTON_DOWN && instance is { } g)
        {
            long now = HostClock.Ns();
            ulong ticks = SDL_GetTicksNS();
            double audioS = g.audioNowS();
            long osNs = now - (long)(ticks - e->common.timestamp);
            g.sdlPresses.Enqueue((osNs, now, audioS - (now - osNs) / 1e9));
        }
        return originalFilter(userdata, e);
    }

    // ---- input as the game sees it ----

    protected override bool OnJoystickPress(JoystickPressEvent e)
    {
        long now = HostClock.Ns();
        double trackS = (track?.CurrentTime ?? 0) / 1000;
        if (!pending.TryDequeue(out var inj)) return false;
        sdlPresses.TryDequeue(out var sdl);
        var press = options.SdlTimestamps
            ? new Press(inj.phase, inj.lane, inj.injectedNs, sdl.osNs, sdl.receivedNs, inj.targetS, sdl.audioS)
            : new Press(inj.phase, inj.lane, inj.injectedNs, frameTimeNs, now, inj.targetS, trackS);
        lock (presses) presses.Add(press);
        return true;
    }

    protected override void UpdateAfterChildren()
    {
        base.UpdateAfterChildren();
        if (judging && video != null && track != null)
            videoSamples.Add((audioNowS(), videoFrameTime(video) / 1000));
    }

    private static readonly PropertyInfo currentFrameTime = typeof(Video).GetProperty("CurrentFrameTime", BindingFlags.Instance | BindingFlags.NonPublic)!;
    private static double videoFrameTime(Video v) => (double)currentFrameTime.GetValue(v)!;

    // ---- audio clock: the BASS mixer position of the track's stream ----

    private static readonly FieldInfo activeStream = typeof(TrackBass).GetField("activeStream", BindingFlags.Instance | BindingFlags.NonPublic)!;
    private int streamHandle;

    private double audioNowS()
    {
        int h = streamHandle;
        if (h == 0) return 0;
        long bytes = BassMix.ChannelGetPosition(h);
        return Bass.ChannelBytes2Seconds(h, bytes);
    }

    private Track startTrack(string name)
    {
        var t = tracks.Get(name) ?? throw new FileNotFoundException(name);
        // TrackBass creates its stream on the audio thread, so wait for the handle
        while ((streamHandle = (int)activeStream.GetValue(t)!) == 0) Thread.Sleep(1);
        t.Start();
        // wait for the audio thread to actually start the channel
        while (!t.IsRunning) Thread.Sleep(1);
        return t;
    }

    private void wait(double seconds) => Thread.Sleep(TimeSpan.FromSeconds(seconds));

    // ---- the session ----

    private void runSession()
    {
        SinkGuard.Check();
        Results.Fill(Host);

        // 1. warm-up and 2. clock: clicks.wav, 5 s discarded then 30 s of 1 kHz samples
        track = startTrack("clicks.wav");
        Console.WriteLine("warm-up");
        wait(5);
        if (options.Phases.Contains("clock"))
        {
            Console.WriteLine("clock");
            var clock = new List<(long, double)>(31000);
            long next = HostClock.Ns();
            for (int i = 0; i < 30000; i++)
            {
                HostClock.SpinUntil(next);
                clock.Add((HostClock.Ns(), audioNowS()));
                next += 1_000_000;
            }
            Results.AudioClock = clock;
        }
        track.Stop();
        streamHandle = 0;

        // 3. latency
        Results.ReportedLatencyMs = Bass.GetInfo(out var info) && info.Latency > 0 ? info.Latency : null;
        if (options.Phases.Contains("latency"))
        {
            Console.WriteLine("latency");
            Results.LoopbackMs = measureLoopback();
        }

        // 4–5. calibration + judgment: one playthrough of clicks.ogg with the chart and the video
        Console.WriteLine("playthrough");
        playthrough();

        // 6. decode
        Console.WriteLine("decode");
        Results.DecodeStock = Decoding.DecodeAll(options.Fixtures);
        Results.Decode = Decoding.LoadAddOns() ? Decoding.DecodeAll(options.Fixtures) : Results.DecodeStock;
        lock (gc.Pauses) Results.GcPausesTotal = gc.Pauses.Count;
        lock (gc.Pauses) Results.GcPauses = gc.Pauses.Where(p => p.startNs >= Results.JudgmentStartNs && p.startNs <= Results.JudgmentEndNs).ToList();
    }

    private List<double> measureLoopback()
    {
        var result = new List<double>();
        try
        {
            using var capture = new MonitorCapture();
            var click = samples.Get("click.wav");
            wait(1);
            for (int i = 0; i < 20; i++)
            {
                long submitted = HostClock.Ns();
                click.Play();
                wait(0.5);
                long? onset = capture.OnsetAfter(submitted, 400_000_000);
                if (onset != null) result.Add((onset.Value - submitted) / 1e6);
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"loopback unavailable: {e.Message}");
        }
        return result;
    }

    private void playthrough()
    {
        var clockSource = startTrackPaused("clicks.ogg");
        // video background on the track's clock
        var videoReady = new ManualResetEventSlim();
        Schedule(() =>
        {
            playfield.Clock = new FramedClock(clockSource);
            playfield.Add(video = new Video(Path.Combine(options.Fixtures, "background.mp4"), false) { RelativeSizeAxes = Axes.Both, FillMode = FillMode.Fit });
            for (int lane = 0; lane < 4; lane++)
                playfield.Add(new Receptor(lane, clockSource));
            videoReady.Set();
        });
        videoReady.Wait();
        wait(1);

        UinputGamepad? pad = options.Phases.Contains("input") ? new UinputGamepad() : null;
        wait(1.5); // let SDL discover the device
        track = clockSource;
        while ((streamHandle = (int)activeStream.GetValue(clockSource)!) == 0) Thread.Sleep(1);
        clockSource.Start();
        while (!clockSource.IsRunning) Thread.Sleep(1);

        Results.JudgmentStartNs = long.MaxValue;
        try
        {
            for (int i = 0; i < noteCount; i++)
            {
                string phase = i < calibrationNotes ? "calibration" : "judgment";
                if (i == calibrationNotes)
                {
                    lock (presses) calibrationOffsetMs = presses.Count > 0 ? presses.Average(p => (p.JudgedS - p.TargetS) * 1000) : 0;
                    Console.WriteLine($"calibration offset {calibrationOffsetMs:F3} ms");
                }
                double target = noteTime(i);
                // coarse wait on host time, then poll the audio clock for the last 2 ms
                while (target - audioNowS() > 0.003) Thread.Sleep(1);
                while (audioNowS() < target) Thread.SpinWait(10);
                if (i == calibrationNotes) { judging = true; Results.JudgmentStartNs = HostClock.Ns(); }
                int lane = i % 4;
                long injected = HostClock.Ns();
                pending.Enqueue((lane, injected, target, phase));
                if (pad != null)
                {
                    pad.Button(lane, true);
                    HostClock.SpinUntil(injected + 30_000_000);
                    pad.Button(lane, false);
                }
            }
            wait(0.5);
        }
        finally
        {
            judging = false;
            Results.JudgmentEndNs = HostClock.Ns();
            pad?.Dispose();
        }
        clockSource.Stop();
        Results.Presses = presses.ToList();
        Results.CalibrationOffsetMs = calibrationOffsetMs;
        Results.Video = videoSamples.ToList();
        lock (PresentNs) Results.PresentNs = PresentNs.Where(t => t >= Results.JudgmentStartNs && t <= Results.JudgmentEndNs).ToList();
        Results.MissedPresses = pending.Count;
    }

    private Track startTrackPaused(string name) => tracks.Get(name) ?? throw new FileNotFoundException(name);

    /// Records the draw-thread time of every frame, just before the frame is submitted for swap.
    private sealed class PresentRecorder : Drawable
    {
        private readonly SpikeGame game;
        public PresentRecorder(SpikeGame game) => this.game = game;
        protected override DrawNode CreateDrawNode() => new Node(this);

        private sealed class Node : DrawNode
        {
            private readonly SpikeGame game;
            public Node(PresentRecorder source) : base(source) => game = source.game;

            protected override void Draw(IRenderer renderer)
            {
                base.Draw(renderer);
                long now = HostClock.Ns();
                lock (game.PresentNs) game.PresentNs.Add(now);
            }
        }
    }

    /// One lane: a receptor plus the scrolling arrows for its notes.
    private sealed class Receptor : Container
    {
        private readonly int lane;
        private readonly Track clock;
        private readonly List<Box> arrows = new();

        public Receptor(int lane, Track clock)
        {
            this.lane = lane;
            this.clock = clock;
            RelativeSizeAxes = Axes.Y;
            Width = 80;
            X = 400 + lane * 100;
            Add(new Box { Size = new Vector2(80, 20), Y = 100, Colour = Color4.Gray });
            for (int i = lane; i < noteCount; i += 4)
                Add(new Box { Size = new Vector2(80, 20), Colour = Color4.Cyan, Y = (float)noteTime(i) });
        }

        protected override void Update()
        {
            base.Update();
            double now = clock.CurrentTime / 1000;
            int k = 0;
            foreach (var child in Children.Skip(1))
            {
                double t = noteTime(lane + 4 * k++);
                child.Y = 100 + (float)((t - now) * 400);
                child.Alpha = t < now ? 0 : 1;
            }
        }
    }
}
