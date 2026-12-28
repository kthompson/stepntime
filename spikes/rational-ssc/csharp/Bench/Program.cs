using System.Diagnostics;
using System.Text;
using Snt.Chart;

// `dump` prints the fixture summaries for cases/fixtures.json; anything else runs the benchmark.
var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, FindUp("cases/rational.json"), "../.."));
var pack = Path.Combine(root, "tests/fixtures/stepmania/SntFixtures");
var files = Directory.GetDirectories(pack).Order(StringComparer.Ordinal)
    .Select(d => Directory.GetFiles(d).Single(f => f.EndsWith(".sm") || f.EndsWith(".ssc")))
    .ToList();

if (args is ["dump"])
{
    foreach (var f in files)
    {
        var tags = MsdTokenizer.Tokenize(File.ReadAllBytes(f));
        Console.WriteLine($"{Path.GetRelativePath(root, f)} {TagSummary.Digest(tags):x16}");
        Console.WriteLine(string.Join(" ", tags.Select(TagSummary.Describe)));
    }
    return;
}

var data = files.Select(File.ReadAllBytes).ToList();
long bytes = data.Sum(d => (long)d.Length);
int[] snaps = [4, 8, 12, 16, 20, 24, 28, 32, 48, 64, 96, 192];
var beats = new List<Rational>();
for (int m = 0; m < 200; m++)
    foreach (var rows in snaps)
        for (int r = 0; r < rows; r++)
            beats.Add(Rational.FromRow(m, r, rows));
var strings = beats.Select(b => b.ToString()).ToArray();
var beatArr = beats.ToArray();

Report("tokenize fixtures", bytes, "MB/s", () =>
{
    long n = 0;
    foreach (var d in data) n += MsdTokenizer.Tokenize(d).Count;
    return n;
});
Report("parse beat", strings.Length, "ns/op", () =>
{
    long n = 0;
    foreach (var s in strings) n += Rational.Parse(s).Den;
    return n;
});
Report("format beat", beatArr.Length, "ns/op", () =>
{
    long n = 0;
    foreach (var b in beatArr) n += b.ToString().Length;
    return n;
});
Report("sub+add+cmp", beatArr.Length, "ns/op", () =>
{
    var sum = Rational.Zero;
    long n = 0;
    for (int i = 1; i < beatArr.Length; i++)
    {
        var d = beatArr[i] - beatArr[i - 1];
        sum += d;
        if (d < Rational.Zero) n++;
    }
    return n + sum.Den;
});

static void Report(string name, long units, string unit, Func<long> body)
{
    var sink = 0L;
    var sw = Stopwatch.StartNew();
    int iters = 0;
    while (sw.ElapsedMilliseconds < 500) { sink += body(); iters++; } // warm-up and tiering
    var times = new List<double>();
    for (int run = 0; run < 7; run++)
    {
        sw.Restart();
        for (int i = 0; i < iters; i++) sink += body();
        times.Add(sw.Elapsed.TotalSeconds / iters);
    }
    times.Sort();
    double t = times[times.Count / 2];
    double v = unit == "MB/s" ? units / t / 1e6 : t / units * 1e9;
    Console.WriteLine($"{name,-20} {v,10:F1} {unit}  (median of 7, {iters} iters/run, sink {sink % 10})");
}

static string FindUp(string marker)
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        if (File.Exists(Path.Combine(dir.FullName, marker))) return dir.FullName;
    throw new DirectoryNotFoundException(marker);
}
