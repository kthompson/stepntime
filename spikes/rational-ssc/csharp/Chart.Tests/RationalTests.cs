using Snt.Chart;

public class RationalTests
{
    public static IEnumerable<object[]> Parse => Cases.Load("rational.json", "parse");
    public static IEnumerable<object[]> Format => Cases.Load("rational.json", "format");
    public static IEnumerable<object[]> New => Cases.Load("rational.json", "new");
    public static IEnumerable<object[]> Arith => Cases.Load("rational.json", "arith");
    public static IEnumerable<object[]> Compare => Cases.Load("rational.json", "compare");
    public static IEnumerable<object[]> FromRow => Cases.Load("rational.json", "from_row");
    public static IEnumerable<object[]> Decimal => Cases.Load("rational.json", "decimal");

    static string Kind(RationalError e) => e switch
    {
        RationalError.Syntax => "syntax",
        RationalError.Range => "range",
        RationalError.NotReduced => "not_reduced",
        RationalError.Overflow => "overflow",
        RationalError.DivideByZero => "divide_by_zero",
        _ => throw new ArgumentOutOfRangeException(nameof(e)),
    };

    static void Expect(Case c, Func<Rational> f)
    {
        if (c.Has("error"))
            Assert.Equal(c.S("error"), Kind(Assert.Throws<RationalException>(() => f()).Kind));
        else
            Assert.Equal(c.S("result"), f().ToString());
    }

    [Theory, MemberData(nameof(Parse))]
    public void Parses(Case c)
    {
        bool ok = Rational.TryParse(c.S("input"), out var r, out var e);
        if (c.Has("error")) { Assert.False(ok); Assert.Equal(c.S("error"), Kind(e)); return; }
        Assert.True(ok, e.ToString());
        Assert.Equal((c.L("num"), c.L("den")), (r.Num, r.Den));
        Assert.Equal(c.S("input"), r.ToString()); // canonical input round-trips
    }

    [Theory, MemberData(nameof(Format))]
    public void Formats(Case c) => Assert.Equal(c.S("output"), new Rational(c.L("num"), c.L("den")).ToString());

    [Theory, MemberData(nameof(New))]
    public void Reduces(Case c)
    {
        if (c.Has("error"))
        {
            Assert.Equal(c.S("error"), Kind(Assert.Throws<RationalException>(() => new Rational(c.L("num"), c.L("den"))).Kind));
            return;
        }
        var r = new Rational(c.L("num"), c.L("den"));
        Assert.Equal((c.L("result_num"), c.L("result_den")), (r.Num, r.Den));
    }

    [Theory, MemberData(nameof(Arith))]
    public void Arithmetic(Case c)
    {
        var a = Rational.Parse(c.S("a"));
        var b = c.Has("b") ? Rational.Parse(c.S("b")) : default;
        Expect(c, () => c.S("op") switch
        {
            "add" => a + b,
            "sub" => a - b,
            "mul" => a * b,
            "div" => a / b,
            "neg" => -a,
            var op => throw new NotSupportedException(op),
        });
    }

    [Theory, MemberData(nameof(Compare))]
    public void Compares(Case c)
    {
        var a = Rational.Parse(c.S("a"));
        var b = Rational.Parse(c.S("b"));
        Assert.Equal(c.L("cmp"), Math.Sign(a.CompareTo(b)));
        Assert.Equal(-c.L("cmp"), Math.Sign(b.CompareTo(a)));
        Assert.Equal(c.L("cmp") == 0, a == b);
    }

    [Theory, MemberData(nameof(FromRow))]
    public void FromRows(Case c) => Expect(c, () => Rational.FromRow(c.L("measure"), c.L("row"), c.L("rows")));

    [Theory, MemberData(nameof(Decimal))]
    public void ParsesDecimals(Case c) => Expect(c, () => Rational.ParseDecimal(c.S("input")));
}
