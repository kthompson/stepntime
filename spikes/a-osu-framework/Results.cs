using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using ManagedBass;
using osu.Framework.Platform;

namespace SpikeA;

public sealed class Results
{
    public string? Error;
    public List<(long hostNs, double audioS)>? AudioClock;
    public double? ReportedLatencyMs;
    public List<double>? LoopbackMs;
    public List<Press> Presses = new();
    public double CalibrationOffsetMs;
    public List<long> PresentNs = new();
    public List<(long startNs, double durationMs, int generation)> GcPauses = new();
    public List<(double audioS, double ptsS)> Video = new();
    public List<JsonObject> Decode = new(), DecodeStock = new();
    public long JudgmentStartNs, JudgmentEndNs;
    public int MissedPresses, GcPausesTotal;

    private JsonObject environment = new();

    public void Fill(GameHost host)
    {
        Bass.GetInfo(out var info);
        var dev = Bass.GetDeviceInfo(Bass.CurrentDevice);
        int rate = info.SampleRate;
        environment = new JsonObject
        {
            ["os"] = osName(),
            ["machine"] = Environment.GetEnvironmentVariable("CI") != null ? "ci" : "local",
            ["cpu"] = cpuName(),
            ["gpu"] = gpuName(),
            ["audio"] = Bass.CurrentDevice <= 0 ? null : new JsonObject
            {
                ["device"] = dev.Name,
                ["api"] = OperatingSystem.IsLinux() ? $"BASS via ALSA ({dev.Driver})" : $"BASS ({dev.Driver})",
                ["sampleRate"] = rate,
                ["bufferFrames"] = rate * Bass.DeviceBufferLength / 1000,
            },
            ["display"] = new JsonObject { ["refreshHz"] = RefreshHz(host) },
            ["versions"] = new JsonObject
            {
                [".NET"] = Environment.Version.ToString(),
                ["osu-framework"] = typeof(osu.Framework.Game).Assembly.GetName().Version?.ToString(),
                ["BASS"] = Bass.Version.ToString(),
                ["BASSmix"] = ManagedBass.Mix.BassMix.Version.ToString(),
                ["renderer"] = host.ResolvedRenderer.ToString(),
            },
        };
    }

    /// Xvfb reports no refresh rate; the harness then assumes 60 Hz (SPIKE_REFRESH_HZ overrides).
    public static double RefreshHz(GameHost host)
    {
        if (double.TryParse(Environment.GetEnvironmentVariable("SPIKE_REFRESH_HZ"), out double hz)) return hz;
        float r = host.Window?.CurrentDisplayMode.Value.RefreshRate ?? 0;
        return r > 0 ? r : 60;
    }

    /// osu-framework logs the GL renderer string at startup.
    private static string gpuName()
    {
        string logs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "stepntime-spike-a", "logs");
        var log = Directory.Exists(logs) ? new DirectoryInfo(logs).GetFiles("*runtime*").MaxBy(f => f.LastWriteTimeUtc) : null;
        if (log != null)
        {
            using var reader = new StreamReader(new FileStream(log.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
            string? line, found = null;
            while ((line = reader.ReadLine()) != null)
                if (line.Contains("GL Renderer:")) found = line.Split("GL Renderer:", 2)[1].Trim();
            if (found != null) return found;
        }
        return "unknown";
    }

    private static string osName()
    {
        if (OperatingSystem.IsLinux() && File.Exists("/etc/os-release"))
        {
            var pretty = File.ReadLines("/etc/os-release").FirstOrDefault(l => l.StartsWith("PRETTY_NAME="))?.Split('=', 2)[1].Trim('"');
            return $"{pretty} (kernel {Environment.OSVersion.Version})";
        }
        return RuntimeInformation.OSDescription;
    }

    private static string cpuName()
    {
        if (OperatingSystem.IsLinux())
        {
            var line = File.ReadLines("/proc/cpuinfo").FirstOrDefault(l => l.StartsWith("model name"));
            if (line != null) return line.Split(':', 2)[1].Trim();
        }
        return RuntimeInformation.ProcessArchitecture.ToString();
    }

    public string ToJson(Options o)
    {
        var events = new JsonArray();
        foreach (var p in Presses)
            events.Add(new JsonObject
            {
                ["phase"] = p.Phase, ["device"] = "gamepad", ["lane"] = p.Lane,
                ["injectedNs"] = p.InjectedNs, ["osNs"] = p.OsNs, ["receivedNs"] = p.ReceivedNs,
                ["targetS"] = p.TargetS, ["judgedS"] = p.JudgedS,
            });

        var root = new JsonObject
        {
            ["format"] = "stepntime-spike-results",
            ["version"] = 1,
            ["prototype"] = new JsonObject
            {
                ["id"] = "a",
                ["variant"] = o.SdlTimestamps ? "sdl-timestamps" : "stock",
                ["name"] = "C# + osu-framework + BASS",
                ["commit"] = Environment.GetEnvironmentVariable("SPIKE_COMMIT") ?? "unknown",
            },
            ["environment"] = environment,
            ["audioClock"] = AudioClock == null ? null : new JsonArray(AudioClock.Select(s => (JsonNode)new JsonObject { ["hostNs"] = s.hostNs, ["audioS"] = s.audioS }).ToArray()),
            ["latency"] = new JsonObject
            {
                ["reportedMs"] = ReportedLatencyMs,
                ["loopbackMs"] = new JsonArray((LoopbackMs ?? new()).Select(v => (JsonNode)v).ToArray()),
            },
            ["input"] = new JsonObject
            {
                ["timestampSource"] = o.SdlTimestamps ? "os" : "frame",
                ["calibrationOffsetMs"] = CalibrationOffsetMs,
                ["events"] = events,
            },
            ["frames"] = new JsonObject { ["presentNs"] = new JsonArray(PresentNs.Select(v => (JsonNode)v).ToArray()) },
            ["gc"] = new JsonObject
            {
                ["collector"] = $"{(System.Runtime.GCSettings.IsServerGC ? "server" : "workstation")}, {(System.Runtime.GCSettings.LatencyMode)}",
                ["pauses"] = new JsonArray(GcPauses.Select(p => (JsonNode)new JsonObject { ["startNs"] = p.startNs, ["durationMs"] = p.durationMs, ["generation"] = p.generation }).ToArray()),
            },
            ["video"] = new JsonObject
            {
                ["fps"] = 30,
                ["samples"] = new JsonArray(Video.Select(s => (JsonNode)new JsonObject { ["audioS"] = s.audioS, ["ptsS"] = s.ptsS }).ToArray()),
            },
            ["decode"] = new JsonArray(Decode.Select(d => (JsonNode)d).ToArray()),
            ["devLoop"] = new JsonArray(),
            ["licence"] = new JsonObject { ["blockingCost"] = false, ["notes"] = "filled in by the agent" },
            ["diagnostics"] = new JsonObject { ["missedPresses"] = MissedPresses, ["decodeWithoutAddOns"] = new JsonArray(DecodeStock.Select(d => (JsonNode)d.DeepClone()).ToArray()), ["gcPausesWholeSession"] = GcPausesTotal, ["error"] = Error },
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
    }
}

public static class Decoding
{
    private static readonly (string format, string codec)[] fixtures =
        { ("ogg", "vorbis"), ("mp3", "mp3"), ("wav", "pcm_s16le"), ("flac", "flac"), ("opus", "opus") };

    public const double ExpectedS = 90;

    /// BASS core has no FLAC or Opus decoder; the BASSFLAC and BASSOPUS add-ons (same licence) supply them.
    /// osu-framework doesn't ship them, so they are loaded from SPIKE_BASS_PLUGINS when set.
    public static bool LoadAddOns()
    {
        string? dir = Environment.GetEnvironmentVariable("SPIKE_BASS_PLUGINS");
        if (dir == null) return false;
        bool any = false;
        foreach (string lib in new[] { "libbassflac.so", "libbassopus.so", "bassflac.dll", "bassopus.dll", "libbassflac.dylib", "libbassopus.dylib" })
        {
            string path = Path.Combine(dir, lib);
            if (File.Exists(path) && Bass.PluginLoad(path) != 0) any = true;
        }
        return any;
    }

    /// Decodes each fixture to the end with BASS, the way osu-framework's tracks load audio.
    public static List<JsonObject> DecodeAll(string dir)
    {
        var list = new List<JsonObject>();
        foreach (var (format, codec) in fixtures)
        {
            string path = Path.Combine(dir, $"clicks.{format}");
            int h = Bass.CreateStream(path, 0, 0, BassFlags.Decode | BassFlags.Float | BassFlags.Prescan);
            double? decoded = null;
            string note;
            if (h == 0)
                note = $"BASS can't open it: {Bass.LastError}";
            else
            {
                Bass.ChannelGetInfo(h, out var ci);
                var buf = new byte[1 << 16];
                long total = 0;
                int n;
                while ((n = Bass.ChannelGetData(h, buf, buf.Length)) > 0) total += n;
                decoded = total / (4.0 * ci.Channels * ci.Frequency);
                note = $"BASS {ci.ChannelType}";
                Bass.StreamFree(h);
            }
            bool ok = decoded != null && Math.Abs(decoded.Value - ExpectedS) <= 0.05;
            list.Add(new JsonObject
            {
                ["format"] = format, ["codec"] = codec, ["ok"] = ok, ["decodedS"] = decoded, ["expectedS"] = ExpectedS, ["note"] = note,
            });
        }
        return list;
    }
}
