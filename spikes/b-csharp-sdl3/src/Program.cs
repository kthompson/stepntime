using System.Runtime.InteropServices;
using System.Text.Json;
using SDL;
using static SDL.SDL3;

namespace SpikeB;

static unsafe class Program
{
    const int NoteCount = 160, CalibrationNotes = 32;
    const double JudgeFromS = 17.75, JudgeToS = 81.75, SongEndS = 82.0;

    static SDL_Window* _window;
    static SDL_Renderer* _renderer;
    static SDL_Texture* _videoTex;
    static double _frameInterval;
    static ulong _nextFrameAbs;
    static bool _quit;

    // Playthrough state (preallocated; the frame loop doesn't allocate).
    static readonly double[] Targets = new double[NoteCount];
    static readonly bool[] Judged = new bool[NoteCount];
    static readonly double[] JudgedS = new double[NoteCount];
    static readonly long[] OsNs = new long[NoteCount];
    static readonly long[] ReceivedNs = new long[NoteCount];
    static readonly long[] SdlNs = new long[NoteCount];
    static readonly long[] Presents = new long[100_000];
    static int _presentCount;
    static readonly double[] WorkVideo = new double[100_000], WorkDraw = new double[100_000], WorkPresent = new double[100_000];
    static readonly double[] VideoAudioS = new double[100_000], VideoPtsS = new double[100_000];
    static int _videoSampleCount;
    static bool _judging, _recording;
    static double _calibrationOffsetMs = double.NaN;
    static uint[] _laneKeycodes = new uint[4];
    static int _unmatchedPresses, _missingOsTimestamp;
    static ulong _sdlTicksOffsetAbs;

    static AudioClock _clock = null!;
    static VideoDecoder? _video;
    static double _displayedPts = double.NaN;

    static int Main(string[] args)
    {
        var opt = Options.Parse(args);
        Host.Init();
        Media.Init();
        using var gc = new GcMonitor();

        for (int i = 0; i < NoteCount; i++) Targets[i] = 2.0 + 0.5 * i;

        Console.WriteLine("loading fixtures");
        var wav = Media.DecodeAudio(Path.Combine(opt.Fixtures, "clicks.wav"));
        var ogg = Media.DecodeAudio(Path.Combine(opt.Fixtures, "clicks.ogg"));
        string videoPath = Path.Combine(opt.Fixtures, "background.mp4");

        // Audio: never the default device. Either miniaudio's null backend or an exactly named sink.
        IntPtr dev = SntAudio.snt_audio_create(opt.NullAudio ? 1 : 0, opt.Sink, opt.Monitor, 48000, 480, out int err);
        if (dev == IntPtr.Zero) { Console.Error.WriteLine($"audio init failed ({err}); sink '{opt.Sink}' not found?"); return 2; }
        string playbackName = SntAudio.Str(SntAudio.snt_audio_playback_name(dev))!;
        Console.WriteLine($"audio: {SntAudio.Str(SntAudio.snt_audio_backend(dev))} -> {playbackName}; capture: {SntAudio.Str(SntAudio.snt_audio_capture_name(dev)) ?? "none"}");
        if (!opt.NullAudio && playbackName != opt.Sink) { Console.Error.WriteLine("refusing: playback device is not the requested sink"); return 2; }
        SntAudio.snt_audio_start(dev);
        if (args.Contains("--probe-audio"))
        {
            // Plays silence only, so the routing can be checked (pactl list sink-inputs) before a real run.
            Console.WriteLine("probe: playing silence for 5 s");
            Thread.Sleep(5000);
            SntAudio.snt_audio_destroy(dev);
            return 0;
        }
        double sr = SntAudio.snt_audio_sample_rate(dev);
        _clock = new AudioClock(dev);

        if (!InitVideo(out double refreshHz, out string rendererName)) return 3;
        _frameInterval = 1.0 / refreshHz;

        var injectorProbe = new Injector(_clock, [], (nuint)SDL_GetNumberProperty(SDL_GetWindowProperties(_window), SDL_PROP_WINDOW_X11_WINDOW_NUMBER, 0));
        for (int l = 0; l < 4; l++) _laneKeycodes[l] = injectorProbe.KeycodeForLane(l);

        var pinWav = GCHandle.Alloc(wav.Pcm, GCHandleType.Pinned);
        var pinOgg = GCHandle.Alloc(ogg.Pcm, GCHandleType.Pinned);

        // 1. Warm-up.
        Console.WriteLine("warm-up");
        SntAudio.snt_audio_play(dev, (float*)pinWav.AddrOfPinnedObject(), (ulong)wav.Frames);
        _clock.Reset();
        _video = new VideoDecoder(videoPath);
        RunFor(5.0);
        _video.Dispose(); _video = null;

        // 2. Audio clock against host time at 1 kHz, continuing the warm-up's playback of clicks.wav.
        Console.WriteLine("audio clock");
        var clockSamples = new List<(long hostNs, double audioS)>(31_000);
        var clockThread = new Thread(() =>
        {
            ulong next = Host.Abs, end = next + 30_000_000_000UL;
            while (next < end)
            {
                while (Host.Abs < next) Thread.SpinWait(20);
                ulong now = Host.Abs;
                clockSamples.Add((Host.ToRel(now), _clock.At(now)));
                next += 1_000_000;
            }
        }) { IsBackground = true, Priority = ThreadPriority.Highest };
        clockThread.Start();
        while (clockThread.IsAlive && !_quit) Frame();

        // 3. Latency.
        Console.WriteLine("latency");
        SntAudio.snt_audio_silence(dev);
        uint period = SntAudio.snt_audio_period_frames(dev), periods = SntAudio.snt_audio_periods(dev);
        double reportedMs = period * periods / sr * 1000.0;
        var loopback = new List<double>();
        bool hasCapture = SntAudio.snt_audio_capture_name(dev) != IntPtr.Zero;
        if (hasCapture)
        {
            RunFor(0.5);
            for (int c = 0; c < 20 && !_quit; c++)
            {
                ulong submit = SntAudio.snt_audio_click(dev);
                ulong deadline = submit + 300_000_000;
                ulong det = 0;
                while (Host.Abs < deadline && (det = SntAudio.snt_audio_click_detected(dev)) == 0) Frame();
                if (det != 0) loopback.Add((det - submit) / 1e6);
                RunFor(0.1);
            }
        }

        // 4 + 5. Calibration and judgment: one playthrough of clicks.ogg with the chart and the video.
        Console.WriteLine("playthrough");
        int gcBefore = GC.CollectionCount(0) + GC.CollectionCount(1) + GC.CollectionCount(2);
        _video = new VideoDecoder(videoPath);
        _displayedPts = double.NaN;
        var injector = new Injector(_clock, Targets, (nuint)SDL_GetNumberProperty(SDL_GetWindowProperties(_window), SDL_PROP_WINDOW_X11_WINDOW_NUMBER, 0));
        SntAudio.snt_audio_play(dev, (float*)pinOgg.AddrOfPinnedObject(), (ulong)ogg.Frames);
        _clock.Reset();
        _judging = true;
        injector.Start();
        long judgeStartNs = 0, judgeEndNs = 0;
        while (!_quit)
        {
            double a = _clock.Now();
            if (a >= SongEndS) break;
            if (!_recording && a >= JudgeFromS && judgeStartNs == 0)
            {
                _calibrationOffsetMs = CalibrationOffsetMs();
                _recording = true;
                judgeStartNs = Host.ToRel(Host.Abs);
            }
            else if (_recording && a >= JudgeToS)
            {
                _recording = false;
                judgeEndNs = Host.ToRel(Host.Abs);
            }
            Frame();
        }
        injector.Stop = true;
        injector.Join();
        _judging = false;
        int gcDuring = GC.CollectionCount(0) + GC.CollectionCount(1) + GC.CollectionCount(2) - gcBefore;
        double fps = _video.Fps;
        _video.Dispose(); _video = null;
        SntAudio.snt_audio_silence(dev);

        static string Pct(double[] v, int n) { var c = v.Take(n).OrderBy(x => x).ToArray(); return n == 0 ? "-" : $"p50 {c[n / 2]:F2} p99 {c[(int)(n * 0.99)]:F2} max {c[^1]:F2}"; }
        Console.WriteLine($"work video {Pct(WorkVideo, _presentCount)} | draw {Pct(WorkDraw, _presentCount)} | present {Pct(WorkPresent, _presentCount)}");

        // 6. Decode every fixture format.
        Console.WriteLine("decode");
        var decode = new List<object>();
        foreach (var f in new[] { "ogg", "mp3", "wav", "flac", "opus" })
        {
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var d = Media.DecodeAudio(Path.Combine(opt.Fixtures, $"clicks.{f}"));
                double secs = d.Frames / (double)d.SampleRate;
                bool ok = Math.Abs(secs - 90.0) <= 0.05;
                decode.Add(new { format = f, codec = d.Codec, ok, decodedS = Math.Round(secs, 6), expectedS = 90.0,
                    note = $"FFmpeg {Media.Version}, resampled to 48 kHz stereo float; {sw.ElapsedMilliseconds} ms" });
            }
            catch (Exception e)
            {
                decode.Add(new { format = f, codec = "?", ok = false, decodedS = (double?)null, expectedS = 90.0, note = e.Message });
            }
        }

        pinWav.Free(); pinOgg.Free();

        // Results.
        var events = new List<object>();
        for (int i = 0; i < NoteCount; i++)
        {
            if (!Judged[i]) continue;
            events.Add(new
            {
                phase = i < CalibrationNotes ? "calibration" : "judgment",
                device = "keyboard",
                lane = i % 4,
                injectedNs = injector.InjectedNs[i],
                osNs = OsNs[i],
                receivedNs = ReceivedNs[i],
                targetS = Targets[i],
                judgedS = Math.Round(JudgedS[i], 9),
                sdlNs = SdlNs[i],
            });
        }
        var gcPauses = gc.Between(judgeStartNs, judgeEndNs);
        var results = new
        {
            format = "stepntime-spike-results",
            version = 1,
            prototype = new { id = "b", variant = opt.Variant, name = "C# + SDL3 + miniaudio + FFmpeg", commit = opt.Commit },
            environment = new
            {
                os = Env.Os(),
                machine = opt.Machine,
                cpu = Env.Cpu(),
                gpu = $"none: Xvfb, SDL renderer '{rendererName}'",
                audio = new
                {
                    device = playbackName,
                    api = opt.NullAudio ? "miniaudio null backend" : $"miniaudio {SntAudio.Str(SntAudio.snt_audio_backend(dev))} backend on {Env.AudioServer()}",
                    sampleRate = (int)sr,
                    bufferFrames = (int)period,
                },
                display = new { refreshHz },
                versions = new Dictionary<string, string>
                {
                    [".NET"] = Environment.Version.ToString(),
                    ["SDL"] = Env.SdlVersion(),
                    ["ppy.SDL3-CS"] = "2026.1217.0",
                    ["miniaudio"] = SntAudio.Str(SntAudio.snt_miniaudio_version())!,
                    ["FFmpeg"] = Media.Version,
                    ["FFmpeg.AutoGen"] = "6.1.0.1",
                },
            },
            audioClock = clockSamples.Select(s => new { hostNs = s.hostNs, audioS = Math.Round(s.audioS, 9) }),
            latency = new { reportedMs = Math.Round(reportedMs, 3), loopbackMs = loopback.Select(x => Math.Round(x, 3)) },
            input = new { timestampSource = "os", calibrationOffsetMs = Math.Round(_calibrationOffsetMs, 6), events },
            frames = new { presentNs = Presents.Take(_presentCount) },
            gc = new
            {
                collector = $"workstation, concurrent={System.Runtime.GCSettings.LatencyMode}",
                pauses = gcPauses.Select(p => new { startNs = p.StartNs, durationMs = Math.Round(p.DurationMs, 4), generation = p.Generation }),
                collectionsDuringPlaythrough = gcDuring,
                pausesWholeRun = gc.Total,
            },
            video = new
            {
                fps,
                samples = Enumerable.Range(0, _videoSampleCount).Select(i => new { audioS = Math.Round(VideoAudioS[i], 6), ptsS = Math.Round(VideoPtsS[i], 6) }),
            },
            decode,
            devLoop = Array.Empty<object>(),
            licence = new { blockingCost = false, notes = "filled in from the dependency review" },
            diagnostics = new
            {
                unmatchedPresses = _unmatchedPresses,
                missingOsTimestamp = _missingOsTimestamp,
                x11KeyPressesSeen = X11Hook.Seen,
                renderer = rendererName,
                pacing = "frame limiter at refreshHz (1 ms sleeps, then spin the last 3 ms, pumping events throughout); Xvfb has no vsync",
            },
        };
        File.WriteAllText(opt.Out, JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = false }));
        Console.WriteLine($"wrote {opt.Out}: {events.Count} events, {_presentCount} frames, {_videoSampleCount} video samples, {gcPauses.Count} GC pauses in judgment, loopback {loopback.Count}");

        SDL_DestroyTexture(_videoTex);
        SDL_DestroyRenderer(_renderer);
        SDL_DestroyWindow(_window);
        SDL_Quit();
        SntAudio.snt_audio_destroy(dev);
        return 0;
    }

    static double CalibrationOffsetMs()
    {
        double sum = 0; int n = 0;
        for (int i = 0; i < CalibrationNotes; i++)
            if (Judged[i]) { sum += (JudgedS[i] - Targets[i]) * 1000; n++; }
        return n == 0 ? 0 : sum / n;
    }

    static bool InitVideo(out double refreshHz, out string rendererName)
    {
        refreshHz = 60; rendererName = "?";
        SDL_SetHint(SDL_HINT_VIDEO_DRIVER, "x11"u8);
        SDL_SetX11EventHook(&X11Hook.Hook, IntPtr.Zero);
        if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO)) { Console.Error.WriteLine($"SDL_Init: {SDL_GetError()}"); return false; }
        SDL_Window* w; SDL_Renderer* r;
        fixed (byte* title = "stepntime spike b"u8)
            if (!SDL_CreateWindowAndRenderer(title, 1280, 720, 0, &w, &r)) { Console.Error.WriteLine($"window: {SDL_GetError()}"); return false; }
        _window = w; _renderer = r;
        rendererName = Marshal.PtrToStringUTF8((IntPtr)Unsafe_SDL_GetRendererName(r)) ?? "?";
        var mode = SDL_GetCurrentDisplayMode(SDL_GetDisplayForWindow(w));
        if (mode != null && mode->refresh_rate > 0) refreshHz = mode->refresh_rate;
        _videoTex = SDL_CreateTexture(r, SDL_PixelFormat.SDL_PIXELFORMAT_IYUV, SDL_TextureAccess.SDL_TEXTUREACCESS_STREAMING, 1280, 720);
        // SDL ticks are CLOCK_MONOTONIC minus SDL's start time; keep the offset to convert event timestamps.
        _sdlTicksOffsetAbs = Host.Abs - SDL_GetTicksNS();
        SDL_RaiseWindow(w);
        Console.WriteLine($"renderer {rendererName}, refresh {refreshHz} Hz");
        return true;
    }

    static void RunFor(double seconds)
    {
        ulong end = Host.Abs + (ulong)(seconds * 1e9);
        while (Host.Abs < end && !_quit) Frame();
    }

    static void PumpEvents()
    {
        SDL_Event ev;
        while (SDL_PollEvent(&ev))
        {
            var type = (SDL_EventType)ev.type;
            if (type == SDL_EventType.SDL_EVENT_QUIT) _quit = true;
            else if (type == SDL_EventType.SDL_EVENT_KEY_DOWN && !ev.key.repeat) OnKeyDown(ref ev.key);
        }
    }

    static void Frame()
    {
        PumpEvents();

        ulong tStart = Host.Abs;
        double a = _clock.Now();
        if (_video != null)
        {
            bool changed = false;
            // Show the frame nearest to the audio time (not the latest one before it).
            double half = 0.5 / _video.Fps;
            while (_video.NextPts <= a + half)
            {
                var f = _video.Next;
                SDL_UpdateYUVTexture(_videoTex, null, f->data[0], f->linesize[0], f->data[1], f->linesize[1], f->data[2], f->linesize[2]);
                _displayedPts = _video.NextPts;
                changed = true;
                if (!_video.Advance()) break;
            }
            _ = changed;
        }

        ulong tVideo = Host.Abs;
        SDL_SetRenderDrawColor(_renderer, 10, 10, 20, 255);
        SDL_RenderClear(_renderer);
        if (_video != null && !double.IsNaN(_displayedPts)) SDL_RenderTexture(_renderer, _videoTex, null, null);
        DrawChart(a);

        ulong tDraw = Host.Abs;
        SDL_RenderPresent(_renderer);
        ulong presented = Host.Abs;
        if (_recording && _presentCount < Presents.Length)
        {
            WorkVideo[_presentCount] = (tVideo - tStart) / 1e6;
            WorkDraw[_presentCount] = (tDraw - tVideo) / 1e6;
            WorkPresent[_presentCount] = (presented - tDraw) / 1e6;
        }
        if (_recording)
        {
            if (_presentCount < Presents.Length) Presents[_presentCount++] = Host.ToRel(presented);
            if (_video != null && !double.IsNaN(_displayedPts) && _videoSampleCount < VideoPtsS.Length)
            {
                VideoAudioS[_videoSampleCount] = _clock.At(presented);
                VideoPtsS[_videoSampleCount++] = _displayedPts;
            }
        }

        // Pace to the display refresh (Xvfb has no vsync): sleep in 1 ms steps, pumping input
        // between them so delivery doesn't wait for the next frame, then spin the last 3 ms.
        ulong interval = (ulong)(_frameInterval * 1e9);
        if (_nextFrameAbs == 0 || presented > _nextFrameAbs + interval) _nextFrameAbs = presented + interval;
        else _nextFrameAbs += interval;
        while (true)
        {
            ulong now = Host.Abs;
            if (now >= _nextFrameAbs) break;
            if (_nextFrameAbs - now > 3_000_000) Thread.Sleep(1);
            else Thread.SpinWait(50);
            PumpEvents();
        }
    }

    static readonly byte[][] LaneColors = [[200, 60, 200], [60, 140, 255], [60, 220, 120], [255, 80, 80]];

    static void DrawChart(double a)
    {
        const float laneX0 = 440, laneW = 100, receptorY = 80, pxPerS = 500;
        for (int l = 0; l < 4; l++)
        {
            SDL_SetRenderDrawColor(_renderer, 230, 230, 230, 255);
            var rr = new SDL_FRect { x = laneX0 + l * laneW + 10, y = receptorY, w = laneW - 20, h = 16 };
            SDL_RenderFillRect(_renderer, &rr);
        }
        if (!_judging) return;
        for (int i = 0; i < NoteCount; i++)
        {
            if (Judged[i]) continue;
            float y = receptorY + (float)((Targets[i] - a) * pxPerS);
            if (y < -40 || y > 760) continue;
            var c = LaneColors[i % 4];
            SDL_SetRenderDrawColor(_renderer, c[0], c[1], c[2], 255);
            var nr = new SDL_FRect { x = laneX0 + (i % 4) * laneW + 15, y = y, w = laneW - 30, h = 24 };
            SDL_RenderFillRect(_renderer, &nr);
        }
    }

    static void OnKeyDown(ref SDL_KeyboardEvent key)
    {
        ulong receivedAbs = Host.Abs;
        int lane = Array.IndexOf(_laneKeycodes, (uint)key.raw);
        if (lane < 0 || !_judging) return;

        ulong osAbs;
        if (X11Hook.TryTake(key.raw, out uint xtime)) osAbs = X11Hook.ToHostAbs(xtime, receivedAbs);
        else { _missingOsTimestamp++; osAbs = _sdlTicksOffsetAbs + key.timestamp; }

        // Judge at the OS timestamp: the audio clock line evaluated at the press's host time.
        double judged = _clock.Raw(osAbs);

        int best = -1; double bestDist = 0.2;
        for (int i = lane; i < NoteCount; i += 4)
        {
            if (Judged[i]) continue;
            double d = Math.Abs(judged - Targets[i]);
            if (d < bestDist) { bestDist = d; best = i; }
        }
        if (best < 0) { _unmatchedPresses++; return; }
        Judged[best] = true;
        JudgedS[best] = judged;
        OsNs[best] = Host.ToRel(osAbs);
        ReceivedNs[best] = Host.ToRel(receivedAbs);
        SdlNs[best] = Host.ToRel(_sdlTicksOffsetAbs + key.timestamp);
    }
}

sealed record Options(string Out, string Fixtures, bool NullAudio, string? Sink, string? Monitor, string Commit, string Machine, string? Variant)
{
    public static Options Parse(string[] args)
    {
        string? Get(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        bool nul = args.Contains("--null-audio");
        string? sink = Get("--sink");
        if (!nul && sink == null) throw new ArgumentException("pass --null-audio or --sink <name>; the default device is never used");
        return new Options(Get("--out") ?? "results-b.json", Get("--fixtures") ?? "fixtures", nul, sink, Get("--monitor"),
            Get("--commit") ?? "unknown", Get("--machine") ?? "local", Get("--variant"));
    }
}

static class Env
{
    public static string Os()
    {
        string pretty = RuntimeInformation.OSDescription;
        try
        {
            var line = File.ReadAllLines("/etc/os-release").FirstOrDefault(l => l.StartsWith("PRETTY_NAME="));
            if (line != null) pretty = $"{line[12..].Trim('"')} (kernel {Environment.OSVersion.Version})";
        }
        catch { }
        return pretty;
    }

    public static string Cpu()
    {
        try { return File.ReadAllLines("/proc/cpuinfo").First(l => l.StartsWith("model name")).Split(':', 2)[1].Trim(); }
        catch { return RuntimeInformation.ProcessArchitecture.ToString(); }
    }

    public static string AudioServer() => Environment.GetEnvironmentVariable("SPIKE_AUDIO_SERVER") ?? "PulseAudio";

    public static string SdlVersion()
    {
        int v = SDL_GetVersion();
        return $"{v / 1000000}.{v / 1000 % 1000}.{v % 1000}";
    }
}
