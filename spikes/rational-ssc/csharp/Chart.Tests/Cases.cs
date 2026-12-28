using System.Text.Json;
using System.Text.Json.Nodes;

static class Cases
{
    public static readonly string SpikeRoot = Find("cases/rational.json");
    public static readonly string RepoRoot = Path.GetFullPath(Path.Combine(SpikeRoot, "../.."));

    static string Find(string marker)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, marker))) return dir.FullName;
        throw new DirectoryNotFoundException(marker);
    }

    public static IEnumerable<object[]> Load(string file, string section) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(SpikeRoot, "cases", file)))![section]!.AsArray()
            .Select(n => new object[] { new Case(n!.AsObject()) });
}

/// <summary>Wraps a JSON case so xUnit shows a readable name per case.</summary>
public sealed class Case(JsonObject json)
{
    public JsonObject Json { get; } = json;
    public string S(string key) => (string)Json[key]!;
    public long L(string key) => (long)Json[key]!;
    public bool Has(string key) => Json.ContainsKey(key);
    public override string ToString() => Json.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
}
