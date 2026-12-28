using System.Text;
using SpikeB.Chart;

public class MsdTokenizerTests
{
    static readonly string Pack = FindPack();

    static string FindPack()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "tests/fixtures/stepmania/SntFixtures"))) dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new DirectoryNotFoundException("fixture pack"), "tests/fixtures/stepmania/SntFixtures");
    }

    static List<MsdTag> Load(string song)
    {
        var file = Directory.GetFiles(Path.Combine(Pack, song)).Single(f => f.EndsWith(".sm") || f.EndsWith(".ssc"));
        // Latin-1 keeps every byte; encoding detection isn't part of the tokenizer.
        return MsdTokenizer.Tokenize(File.ReadAllText(file, Encoding.Latin1));
    }

    [Fact]
    public void TokenizesEveryFixture()
    {
        foreach (var dir in Directory.GetDirectories(Pack))
        {
            var tags = Load(Path.GetFileName(dir));
            Assert.Contains(tags, t => t.UpperName == "TITLE");
            Assert.Contains(tags, t => t.UpperName is "NOTES" or "NOTEDATA");
        }
    }

    [Fact]
    public void RecoversMalformedTags()
    {
        var tags = MsdTokenizer.Tokenize(File.ReadAllText(Path.Combine(Pack, "10-malformed-tags/10-malformed-tags.ssc"), Encoding.UTF8));
        Assert.Equal(["10 Wrong Title", "10 Malformed Tags"], tags.Where(t => t.Name == "TITLE").Select(t => t.Value));
        Assert.Equal("lowercase tag name", tags.Single(t => t.UpperName == "SUBTITLE").Value);
        Assert.Equal("StepNTime Fixtures", tags.Single(t => t.Name == "ARTIST").Value);
        Assert.Empty(tags.Single(t => t.Name == "ANOTHERUNKNOWN").Params);
        Assert.Equal("", tags.Single(t => t.Name == "OFFSET").Value);
        Assert.Equal("0.000=110.000", tags.Single(t => t.Name == "BPMS").Value);
        Assert.DoesNotContain(tags, t => t.Name.Contains("stray"));
    }

    [Fact]
    public void UnterminatedValuesEndAtNextTagLineOrEof()
    {
        var tags = Load("09-malformed-missing-semicolon");
        var subtitle = tags.Single(t => t.Name == "SUBTITLE");
        Assert.Equal("unterminated tags", subtitle.Value);
        Assert.False(subtitle.Terminated);
        Assert.Equal("0.000", tags.Single(t => t.Name == "OFFSET").Value);
        var last = tags.Last();
        Assert.Equal("NOTES", last.Name);
        Assert.False(last.Terminated);
        Assert.Equal(6, last.Params.Count);
    }

    [Fact]
    public void ParsesTimingListsExactly()
    {
        var warnings = new List<string>();
        var bpms = TimingList.Parse("0.000=120.000, 28.500=60.5,junk,4=", warnings);
        Assert.Equal([(Rational.Zero, Rational.FromInt(120)), (new Rational(57, 2), new Rational(121, 2))], bpms);
        Assert.Equal(2, warnings.Count);
    }
}
