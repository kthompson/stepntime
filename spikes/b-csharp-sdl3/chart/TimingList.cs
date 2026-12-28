namespace SpikeB.Chart;

/// <summary>Parses <c>beat=value,beat=value</c> lists such as <c>#BPMS</c> exactly, skipping junk entries.</summary>
public static class TimingList
{
    public static List<(Rational Beat, Rational Value)> Parse(string value, List<string>? warnings = null)
    {
        var result = new List<(Rational, Rational)>();
        foreach (var raw in value.Split(','))
        {
            var entry = raw.Trim();
            if (entry.Length == 0) continue;
            var parts = entry.Split('=');
            if (parts.Length < 2 || !Rational.TryParseDecimal(parts[0], out var beat) || !Rational.TryParseDecimal(parts[1], out var v))
            {
                warnings?.Add($"skipped timing entry '{entry}'");
                continue;
            }
            result.Add((beat, v));
        }
        return result;
    }
}
