using System.Globalization;

namespace Snt.Chart;

public enum RationalError { Syntax, Range, NotReduced, Overflow, DivideByZero }

public sealed class RationalException(RationalError kind, string message) : Exception(message)
{
    public RationalError Kind { get; } = kind;
}

/// <summary>
/// Reduced 64-bit rational beat (ADR-0006). <c>Den</c> is positive and <c>|Num|</c> is at most
/// <see cref="long.MaxValue"/>, so negation never overflows. Intermediates are 128-bit, so a
/// result that fits after reduction never overflows spuriously; one that doesn't fit throws.
/// </summary>
public readonly struct Rational : IEquatable<Rational>, IComparable<Rational>
{
    public long Num { get; }
    public long Den { get; }

    public static readonly Rational Zero = new(0, 1, true);
    public static readonly Rational One = new(1, 1, true);

    Rational(long num, long den, bool _) { Num = num; Den = den; }

    public Rational(long num, long den) => (Num, Den) = Make(num, den);

    public static Rational FromInt(long n) => new(n, 1);

    static (long, long) Make(Int128 num, Int128 den)
    {
        if (den == 0) throw new RationalException(RationalError.DivideByZero, "denominator is zero");
        if (den < 0) { num = -num; den = -den; }
        var g = Gcd(num < 0 ? -num : num, den);
        num /= g; den /= g;
        if (num > long.MaxValue || num < -long.MaxValue || den > long.MaxValue)
            throw new RationalException(RationalError.Overflow, "result does not fit in 64 bits");
        return ((long)num, (long)den);
    }

    static Rational From(Int128 num, Int128 den)
    {
        var (n, d) = Make(num, den);
        return new Rational(n, d, true);
    }

    static Int128 Gcd(Int128 a, Int128 b)
    {
        while (b != 0) (a, b) = (b, a % b);
        return a == 0 ? 1 : a;
    }

    public static Rational operator +(Rational a, Rational b) => From((Int128)a.Num * b.Den + (Int128)b.Num * a.Den, (Int128)a.Den * b.Den);
    public static Rational operator -(Rational a, Rational b) => From((Int128)a.Num * b.Den - (Int128)b.Num * a.Den, (Int128)a.Den * b.Den);
    public static Rational operator *(Rational a, Rational b) => From((Int128)a.Num * b.Num, (Int128)a.Den * b.Den);
    public static Rational operator /(Rational a, Rational b) => From((Int128)a.Num * b.Den, (Int128)a.Den * b.Num);
    public static Rational operator -(Rational a) => new(-a.Num, a.Den, true);

    public int CompareTo(Rational other) => ((Int128)Num * other.Den).CompareTo((Int128)other.Num * Den);
    public static bool operator <(Rational a, Rational b) => a.CompareTo(b) < 0;
    public static bool operator >(Rational a, Rational b) => a.CompareTo(b) > 0;
    public static bool operator <=(Rational a, Rational b) => a.CompareTo(b) <= 0;
    public static bool operator >=(Rational a, Rational b) => a.CompareTo(b) >= 0;
    public bool Equals(Rational other) => Num == other.Num && Den == other.Den;
    public override bool Equals(object? obj) => obj is Rational r && Equals(r);
    public static bool operator ==(Rational a, Rational b) => a.Equals(b);
    public static bool operator !=(Rational a, Rational b) => !a.Equals(b);
    public override int GetHashCode() => HashCode.Combine(Num, Den);

    /// <summary>The only lossy conversion; gameplay does it once at load time.</summary>
    public double ToDouble() => (double)Num / Den;

    /// <summary>Beat of a note row: 4·measure + 4·row/rows (ADR-0006).</summary>
    public static Rational FromRow(long measure, long row, long rows)
    {
        if (measure < 0 || rows <= 0 || row < 0 || row >= rows)
            throw new RationalException(RationalError.Range, $"row {row}/{rows} of measure {measure}");
        return From((Int128)4 * measure * rows + (Int128)4 * row, rows);
    }

    /// <summary>Canonical chart form: <c>"W"</c> or <c>"W+N/D"</c>, W = floor, 0 &lt; N &lt; D.</summary>
    public override string ToString()
    {
        if (Den == 1) return Num.ToString(CultureInfo.InvariantCulture);
        Int128 w = Num / Den;
        if (Num % Den < 0) w--;
        Int128 n = Num - w * Den;
        return string.Create(CultureInfo.InvariantCulture, $"{w}+{n}/{Den}");
    }

    public static Rational Parse(ReadOnlySpan<char> s) =>
        TryParse(s, out var r, out var e) ? r : throw new RationalException(e, $"bad beat '{s}': {e}");

    public static bool TryParse(ReadOnlySpan<char> s, out Rational value, out RationalError error)
    {
        value = Zero;
        bool neg = s.Length > 0 && s[0] == '-';
        var rest = neg ? s[1..] : s;
        int plus = rest.IndexOf('+');
        var wPart = plus < 0 ? rest : rest[..plus];
        if (!Canonical(wPart) || (neg && wPart is "0")) { error = RationalError.Syntax; return false; }
        if (plus < 0)
        {
            if (!Digits(wPart, out var whole)) { error = RationalError.Overflow; return false; }
            value = new Rational(neg ? -whole : whole, 1, true);
            error = default;
            return true;
        }
        var frac = rest[(plus + 1)..];
        int slash = frac.IndexOf('/');
        if (slash < 0 || !Canonical(frac[..slash]) || !Canonical(frac[(slash + 1)..])) { error = RationalError.Syntax; return false; }
        if (!Digits(wPart, out var w) || !Digits(frac[..slash], out var n) || !Digits(frac[(slash + 1)..], out var d))
        { error = RationalError.Overflow; return false; }
        if (n <= 0 || n >= d) { error = RationalError.Range; return false; }
        if (Gcd(n, d) != 1) { error = RationalError.NotReduced; return false; }
        Int128 num = ((Int128)(neg ? -w : w)) * d + n;
        if (num > long.MaxValue || num < -long.MaxValue) { error = RationalError.Overflow; return false; }
        value = new Rational((long)num, d, true);
        error = default;
        return true;
    }

    // "0" or digits without a leading zero.
    static bool Canonical(ReadOnlySpan<char> s)
    {
        if (s.IsEmpty || (s[0] == '0' && s.Length > 1)) return false;
        foreach (var c in s) if (c is < '0' or > '9') return false;
        return true;
    }

    static bool Digits(ReadOnlySpan<char> s, out long value)
    {
        Int128 v = 0;
        foreach (var c in s)
        {
            v = v * 10 + (c - '0');
            if (v > long.MaxValue) { value = 0; return false; }
        }
        value = (long)v;
        return true;
    }

    /// <summary>Exact decimal such as <c>"-12.250"</c>, <c>".5"</c> or <c>"3."</c> (StepMania input). No exponent, no float.</summary>
    public static Rational ParseDecimal(ReadOnlySpan<char> s) =>
        TryParseDecimal(s, out var r, out var e) ? r : throw new RationalException(e, $"bad decimal '{s}': {e}");

    public static bool TryParseDecimal(ReadOnlySpan<char> s, out Rational value, out RationalError error)
    {
        value = Zero;
        error = RationalError.Syntax;
        bool neg = false;
        if (s.Length > 0 && s[0] is '-' or '+') { neg = s[0] == '-'; s = s[1..]; }
        int dot = s.IndexOf('.');
        var ip = dot < 0 ? s : s[..dot];
        var fp = (dot < 0 ? ReadOnlySpan<char>.Empty : s[(dot + 1)..]).TrimEnd('0');
        if (dot >= 0 && s[(dot + 1)..].ContainsAnyExcept("0123456789")) return false;
        if (ip.ContainsAnyExcept("0123456789")) return false;
        if (ip.IsEmpty && (dot < 0 || s.Length == 1)) return false;
        Int128 num = 0, den = 1;
        error = RationalError.Overflow;
        foreach (var c in ip) { num = num * 10 + (c - '0'); if (num > long.MaxValue) return false; }
        foreach (var c in fp)
        {
            num = num * 10 + (c - '0'); den *= 10;
            if (den > long.MaxValue * (Int128)10) return false;
        }
        try { value = From(neg ? -num : num, den); }
        catch (RationalException) { return false; }
        error = default;
        return true;
    }
}
