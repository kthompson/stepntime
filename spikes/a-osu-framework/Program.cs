using osu.Framework;
using osu.Framework.Configuration;
using SpikeA;

var options = Options.Parse(args);
using var host = Host.GetSuitableDesktopHost("stepntime-spike-a");
var game = new SpikeGame(options);
host.Run(game);
File.WriteAllText(options.Out, game.Results.ToJson(options));
Console.WriteLine($"wrote {options.Out}");
return game.Results.Error == null ? 0 : 1;

public sealed record Options(string Fixtures, string Out, bool SdlTimestamps, FrameSync FrameSync, HashSet<string> Phases)
{
    public static Options Parse(string[] args)
    {
        string fixtures = "fixtures", output = "results-a.json";
        bool sdl = false;
        var sync = FrameSync.VSync;
        var phases = new HashSet<string> { "clock", "latency", "input" };
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--fixtures": fixtures = args[++i]; break;
                case "--out": output = args[++i]; break;
                case "--sdl-timestamps": sdl = true; break;
                case "--frame-sync": sync = Enum.Parse<FrameSync>(args[++i]); break;
                case "--phases": phases = args[++i].Split(',').ToHashSet(); break;
                default: throw new ArgumentException($"unknown argument {args[i]}");
            }
        }
        return new Options(Path.GetFullPath(fixtures), Path.GetFullPath(output), sdl, sync, phases);
    }
}
