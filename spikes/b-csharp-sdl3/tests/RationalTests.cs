using SpikeB.Chart;

public class RationalTests
{
    [Fact]
    public void ReducesAndNormalisesSign()
    {
        var r = new Rational(6, -8);
        Assert.Equal(-3, r.Num);
        Assert.Equal(4, r.Den);
    }

    [Fact]
    public void Arithmetic()
    {
        var a = new Rational(1, 3);
        var b = new Rational(1, 6);
        Assert.Equal(new Rational(1, 2), a + b);
        Assert.Equal(new Rational(1, 6), a - b);
        Assert.Equal(new Rational(1, 18), a * b);
        Assert.Equal(Rational.FromInt(2), a / b);
        Assert.True(b < a);
    }

    [Fact]
    public void OddSnapsAreExact()
    {
        // Row 7 of a 20-row measure 2: 8 + 28/20 = 47/5. Not representable at 48 rows per beat.
        Assert.Equal(new Rational(47, 5), Rational.FromRow(2, 7, 20));
        // 1/28 stream: 28 rows sum to exactly one measure.
        var sum = Rational.Zero;
        for (int i = 0; i < 28; i++) sum += new Rational(4, 28);
        Assert.Equal(Rational.FromInt(4), sum);
    }

    [Fact]
    public void ParsesDecimalsExactly()
    {
        Assert.Equal(new Rational(1, 2), Rational.ParseDecimal("0.500"));
        Assert.Equal(new Rational(-49, 4), Rational.ParseDecimal(" -12.250 "));
        Assert.Equal(new Rational(1, 10), Rational.ParseDecimal("0.1")); // not 0.1000000000000000055
        Assert.False(Rational.TryParseDecimal("1e3", out _));
        Assert.False(Rational.TryParseDecimal("abc", out _));
        Assert.False(Rational.TryParseDecimal("", out _));
    }

    [Fact]
    public void OverflowThrowsInsteadOfWrapping()
    {
        var big = Rational.FromInt(long.MaxValue);
        Assert.Throws<OverflowException>(() => big + Rational.One);
        // Intermediates beyond 64 bits are fine when the result fits.
        var x = new Rational(long.MaxValue, 3);
        Assert.Equal(Rational.FromInt(long.MaxValue), x * Rational.FromInt(3));
    }
}
