using System.Text;

namespace SpikeB.Chart;

/// <summary>One <c>#NAME:param:param;</c> tag. <see cref="Line"/> is 1-based.</summary>
public sealed record MsdTag(string Name, IReadOnlyList<string> Params, int Line, bool Terminated)
{
    public string Value => Params.Count > 0 ? Params[0] : "";
    public string UpperName => Name.ToUpperInvariant();
}

/// <summary>
/// Tokenizer for the MSD syntax shared by <c>.sm</c> and <c>.ssc</c>, with StepMania's recovery
/// rules: <c>//</c> comments run to end of line, a <c>#</c> that is the first non-blank character
/// of a line ends an unterminated value, text between tags is ignored, <c>\</c> escapes the next
/// character, and the last value may run to end of file. Works on decoded text; encoding
/// detection (UTF-8, Shift-JIS, Latin-1) is the caller's job.
/// </summary>
public static class MsdTokenizer
{
    public static List<MsdTag> Tokenize(string text)
    {
        var tags = new List<MsdTag>();
        var param = new StringBuilder();
        var parameters = new List<string>();
        int i = 0, line = 1, tagLine = 0;
        bool inTag = false, lineStart = true;
        if (text.Length > 0 && text[0] == '\uFEFF') i = 1;

        void Finish(bool terminated)
        {
            parameters.Add(param.ToString());
            param.Clear();
            string name = parameters[0].Trim();
            tags.Add(new MsdTag(name, parameters.Skip(1).Select(TrimValue).ToList(), tagLine, terminated));
            parameters.Clear();
            inTag = false;
        }

        while (i < text.Length)
        {
            char c = text[i];
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n') i++;
                continue;
            }
            if (c == '\n') { line++; lineStart = true; if (inTag) param.Append('\n'); i++; continue; }
            if (c == '\r') { i++; continue; }

            bool blank = c is ' ' or '\t';
            if (c == '#' && (lineStart || !inTag))
            {
                if (inTag) Finish(terminated: false);
                inTag = true;
                tagLine = line;
                lineStart = false;
                i++;
                continue;
            }
            if (!blank) lineStart = false;
            if (!inTag) { i++; continue; } // stray text between tags

            if (c == '\\' && i + 1 < text.Length) { param.Append(text[i + 1]); i += 2; continue; }
            if (c == ':') { parameters.Add(param.ToString()); param.Clear(); i++; continue; }
            if (c == ';') { Finish(terminated: true); i++; continue; }
            param.Append(c);
            i++;
        }
        if (inTag) Finish(terminated: false);
        return tags;
    }

    static string TrimValue(string s) => s.Trim(' ', '\t', '\n');
}
