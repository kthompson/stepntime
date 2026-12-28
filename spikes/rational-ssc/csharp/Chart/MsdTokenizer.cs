namespace Snt.Chart;

/// <summary>
/// One <c>#NAME:param:...;</c> tag. Name and params are raw bytes: the tokenizer doesn't decode
/// text, because <c>.sm</c> files can be UTF-8, Shift-JIS or Latin-1. <see cref="Line"/> is the
/// 1-based line of the <c>#</c>. <see cref="Terminated"/> is false when the tag was recovered
/// without its <c>;</c>.
/// </summary>
public sealed record MsdTag(byte[] Name, IReadOnlyList<byte[]> Params, int Line, bool Terminated);

/// <summary>
/// Tokenizer for the MSD syntax of <c>.sm</c> and <c>.ssc</c>, with StepMania's recovery rules
/// (<c>MsdFile.cpp</c>): <c>//</c> comments run to end of line, even inside values; a <c>#</c> that
/// is the first non-blank byte of a line ends an unterminated value; text between tags is
/// ignored; <c>\</c> escapes the next byte; the last value may run to end of file. A leading
/// UTF-8 BOM is skipped and CR bytes are dropped. Names and params are trimmed of blanks and LF.
/// </summary>
public static class MsdTokenizer
{
    public static List<MsdTag> Tokenize(ReadOnlySpan<byte> s)
    {
        var tags = new List<MsdTag>();
        var param = new List<byte>(64);
        var parameters = new List<byte[]>();
        int i = 0, line = 1, tagLine = 0;
        bool inTag = false, lineStart = true;
        if (s.StartsWith("\uFEFF"u8)) i = 3;

        void Finish(bool terminated)
        {
            parameters.Add(Trim(param));
            param.Clear();
            tags.Add(new MsdTag(parameters[0], parameters.GetRange(1, parameters.Count - 1), tagLine, terminated));
            parameters.Clear();
            inTag = false;
        }

        while (i < s.Length)
        {
            byte c = s[i];
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '/')
            {
                var nl = s[i..].IndexOf((byte)'\n');
                i = nl < 0 ? s.Length : i + nl;
                continue;
            }
            switch (c)
            {
                case (byte)'\n':
                    line++;
                    lineStart = true;
                    if (inTag) param.Add(c);
                    i++;
                    continue;
                case (byte)'\r':
                    i++;
                    continue;
                case (byte)'#' when lineStart || !inTag:
                    if (inTag) Finish(terminated: false);
                    inTag = true;
                    tagLine = line;
                    lineStart = false;
                    i++;
                    continue;
            }
            if (c is not ((byte)' ' or (byte)'\t')) lineStart = false;
            if (!inTag)
            {
                // Outside a tag StepMania skips an escaped byte too, so "\#" doesn't start one.
                if (c == '\\' && i + 1 < s.Length && s[i + 1] == '\n') line++;
                i += c == '\\' ? 2 : 1;
                continue;
            }

            switch (c)
            {
                case (byte)'\\':
                    if (i + 1 < s.Length)
                    {
                        param.Add(s[i + 1]);
                        if (s[i + 1] == '\n') line++;
                    }
                    i += 2;
                    break;
                case (byte)':':
                    parameters.Add(Trim(param));
                    param.Clear();
                    i++;
                    break;
                case (byte)';':
                    Finish(terminated: true);
                    i++;
                    break;
                default:
                    param.Add(c);
                    i++;
                    break;
            }
        }
        if (inTag) Finish(terminated: false);
        return tags;
    }

    static byte[] Trim(List<byte> b)
    {
        int start = 0, end = b.Count;
        while (start < end && IsBlank(b[start])) start++;
        while (end > start && IsBlank(b[end - 1])) end--;
        return b.GetRange(start, end - start).ToArray();
    }

    static bool IsBlank(byte b) => b is (byte)' ' or (byte)'\t' or (byte)'\n';
}
