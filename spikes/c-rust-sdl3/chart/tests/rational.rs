// The same cases as (b)'s RationalTests.cs, plus the chart format's "W+N/D" beat form.
use chart::{Rational, RationalError};

fn r(n: i64, d: i64) -> Rational {
    Rational::new(n, d).unwrap()
}

#[test]
fn reduces_and_normalises_sign() {
    let x = r(6, -8);
    assert_eq!((x.num(), x.den()), (-3, 4));
}

#[test]
fn arithmetic() {
    let (a, b) = (r(1, 3), r(1, 6));
    assert_eq!(a + b, r(1, 2));
    assert_eq!(a - b, r(1, 6));
    assert_eq!(a * b, r(1, 18));
    assert_eq!(a / b, Rational::from_int(2));
    assert!(b < a);
}

#[test]
fn odd_snaps_are_exact() {
    // Row 7 of a 20-row measure 2: 8 + 28/20 = 47/5. Not representable at 48 rows per beat.
    assert_eq!(Rational::from_row(2, 7, 20).unwrap(), r(47, 5));
    // 1/28 stream: 28 rows sum to exactly one measure.
    let sum = (0..28).fold(Rational::ZERO, |s, _| s + r(4, 28));
    assert_eq!(sum, Rational::from_int(4));
}

#[test]
fn parses_decimals_exactly() {
    assert_eq!(Rational::parse_decimal("0.500").unwrap(), r(1, 2));
    assert_eq!(Rational::parse_decimal(" -12.250 ").unwrap(), r(-49, 4));
    assert_eq!("0.1".parse::<Rational>().unwrap(), r(1, 10)); // not 0.1000000000000000055
    for bad in ["1e3", "abc", "", "-", "."] {
        assert!(Rational::parse_decimal(bad).is_err(), "{bad}");
    }
}

#[test]
fn overflow_is_an_error_instead_of_wrapping() {
    let big = Rational::from_int(i64::MAX);
    assert_eq!(big.checked_add(Rational::ONE), Err(RationalError::Overflow));
    assert!(std::panic::catch_unwind(|| big + Rational::ONE).is_err());
    // Intermediates beyond 64 bits are fine when the result fits.
    assert_eq!(r(i64::MAX, 3) * Rational::from_int(3), big);
    assert_eq!(Rational::new(1, 0), Err(RationalError::DivideByZero));
}

#[test]
fn beat_form_round_trips() {
    for (s, v) in [("0", r(0, 1)), ("12+3/4", r(51, 4)), ("-1+1/2", r(-1, 2)), ("-3", r(-3, 1))] {
        assert_eq!(Rational::parse_beat(s).unwrap(), v, "{s}");
        assert_eq!(v.to_beat_string(), s);
    }
    for bad in ["1+2/4", "1+4/4", "1+0/3", "-1/2", "1.5", "+1", "1+-1/2", ""] {
        assert!(Rational::parse_beat(bad).is_err(), "{bad}");
    }
}
