using System.Text;
using Snt.Chart;

public class TokenizerTests
{
    public static IEnumerable<object[]> Tokenize => Cases.Load("tokenize.json", "tokenize");
    public static IEnumerable<object[]> Fixtures => Cases.Load("fixtures.json", "fixtures");

    [Theory, MemberData(nameof(Tokenize))]
    public void Tokenizes(Case c)
    {
        byte[] input = c.Has("input") ? Encoding.UTF8.GetBytes(c.S("input")) : Convert.FromHexString(c.S("input_hex"));
        var tags = MsdTokenizer.Tokenize(input);
        var expected = c.Json["tags"]!.AsArray().Select(t => t!.AsObject()).ToList();
        Assert.Equal(expected.Count, tags.Count);
        for (int i = 0; i < tags.Count; i++)
        {
            var e = expected[i];
            Assert.Equal((string)e["name"]!, Encoding.UTF8.GetString(tags[i].Name));
            var ps = e.ContainsKey("params")
                ? e["params"]!.AsArray().Select(p => Encoding.UTF8.GetBytes((string)p!))
                : e["params_hex"]!.AsArray().Select(p => Convert.FromHexString((string)p!));
            Assert.Equal(ps.Select(Convert.ToHexString), tags[i].Params.Select(Convert.ToHexString));
            Assert.Equal((int)e["line"]!, tags[i].Line);
            Assert.Equal((bool)e["terminated"]!, tags[i].Terminated);
        }
    }

    [Theory, MemberData(nameof(Fixtures))]
    public void TokenizesFixture(Case c)
    {
        var tags = MsdTokenizer.Tokenize(File.ReadAllBytes(Path.Combine(Cases.RepoRoot, c.S("file"))));
        Assert.Equal(c.Json["tags"]!.AsArray().Select(t => (string)t!), tags.Select(TagSummary.Describe));
        Assert.Equal(c.S("fnv1a64"), TagSummary.Digest(tags).ToString("x16"));
        foreach (var check in c.Json["checks"]!.AsArray())
        {
            var tag = tags[(int)check!["index"]!];
            Assert.Equal(check["params_hex"]!.AsArray().Select(p => (string)p!), tag.Params.Select(p => Convert.ToHexString(p).ToLowerInvariant()));
        }
    }
}
