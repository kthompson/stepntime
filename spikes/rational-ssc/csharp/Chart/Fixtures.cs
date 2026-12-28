namespace Snt.Chart;

/// <summary>Compact summaries the shared fixture cases compare against.</summary>
public static class TagSummary
{
    /// <summary><c>NAME@line/params</c>, with a trailing <c>!</c> when the tag had no <c>;</c>.</summary>
    public static string Describe(MsdTag t) =>
        $"{System.Text.Encoding.Latin1.GetString(t.Name)}@{t.Line}/{t.Params.Count}{(t.Terminated ? "" : "!")}";

    /// <summary>FNV-1a 64 over every name and param byte, with 0x00 after each field and 0x01 after each tag.</summary>
    public static ulong Digest(IEnumerable<MsdTag> tags)
    {
        ulong h = 0xcbf29ce484222325;
        void Add(byte b) { h ^= b; h *= 0x100000001b3; }
        foreach (var t in tags)
        {
            foreach (var b in t.Name) Add(b);
            Add(0);
            foreach (var p in t.Params) { foreach (var b in p) Add(b); Add(0); }
            Add(1);
        }
        return h;
    }
}
