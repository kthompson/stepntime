using System.Globalization;
using System.Numerics;

namespace SpikeB.Chart;

/// <summary>
/// Reduced 64-bit rational (ADR-0006). The denominator is always positive. Arithmetic throws
/// <see cref="OverflowException"/> instead of wrapping; intermediate products use 128-bit integers
/// so a result that fits after reduction doesn't overflow spuriously.
/// </summary>
public readonly struct Rational : IEquatable<Rational>, IComparable<Rational>
{
    public long Num { get; }
    public long Den { get; }

    public static readonly Rational Zero = new(0, 1);
    public static readonly Rational One = new(1, 1);

    public Rational(long num, long den)
    {
        if (den == 0) throw new DivideByZeroException("denominator is zero");
        (Num, Den) = Reduce(num, den);
    }

    Rational(long num, long den, bool _) { Num = num; Den = den; }

    public static Rational FromInt(long n) => new(n, 1, true);

    static (long, long) Reduce(Int128 num, Int128 den)
    {
        if (den < 0) { num = -num; den = -den; }
        var g = Int128.Abs(Gcd(num, den));
        if (g > 1) { num /= g; den /= g; }
        return (checked((long)num), checked((long)den));
    }

    static Int128 Gcd(Int128 a, Int128 b)
    {
        a = Int128.Abs(a); b = Int128.Abs(b);
        while (b != 0) (a, b) = (b, a % b);
        return a == 0 ? 1 : a;
    }

    static Rational Make(Int128 num, Int128 den)
    {
        var (n, d) = Reduce(num, den);
        return new Rational(n, d, true);
    }

    public static Rational operator +(Rational a, Rational b) => Make((Int128)a.Num * b.Den + (Int128)b.Num * a.Den, (Int128)a.Den * b.Den);
    public static Rational operator -(Rational a, Rational b) => Make((Int128)a.Num * b.Den - (Int128)b.Num * a.Den, (Int128)a.Den * b.Den);
    public static Rational operator *(Rational a, Rational b) => Make((Int128)a.Num * b.Num, (Int128)a.Den * b.Den);
    public static Rational operator /(Rational a, Rational b)
    {
        if (b.Num == 0) throw new DivideByZeroException();
        return Make((Int128)a.Num * b.Den, (Int128)a.Den * b.Num);
    }
    public static Rational operator -(Rational a) => new(checked(-a.Num), a.Den, true);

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
    public override string ToString() => Den == 1 ? Num.ToString(CultureInfo.InvariantCulture) : $"{Num}/{Den}";

    /// <summary>The only lossy conversion; gameplay does it once at load time.</summary>
    public double ToDouble() => (double)Num / Den;

    /// <summary>Beat of a note row: 4·measure + 4·row/rows (ADR-0006).</summary>
    public static Rational FromRow(long measure, long row, long rowsInMeasure) =>
        FromInt(4) * FromInt(measure) + new Rational(checked(4 * row), rowsInMeasure);

    /// <summary>Parses an exact decimal such as "-12.250" or "3". No exponents, no float on the way.</summary>
    public static bool TryParseDecimal(ReadOnlySpan<char> s, out Rational value)
    {
        value = Zero;
        s = s.Trim();
        if (s.IsEmpty) return false;
        bool neg = false;
        if (s[0] is '-' or '+') { neg = s[0] == '-'; s = s[1..]; }
        BigInteger num = 0, den = 1;
        bool digits = false, dot = false;
        foreach (char c in s)
        {
            if (c == '.' && !dot) { dot = true; continue; }
            if (c is < '0' or > '9') return false;
            num = num * 10 + (c - '0');
            if (dot) den *= 10;
            digits = true;
        }
        if (!digits) return false;
        var g = BigInteger.GreatestCommonDivisor(num, den);
        num /= g; den /= g;
        if (num > long.MaxValue || den > long.MaxValue) return false;
        value = new Rational(neg ? -(long)num : (long)num, (long)den);
        return true;
    }

    public static Rational ParseDecimal(string s) =>
        TryParseDecimal(s, out var r) ? r : throw new FormatException($"not a decimal: '{s}'");
}
