use std::cmp::Ordering;
use std::fmt;
use std::ops::{Add, Div, Mul, Neg, Sub};
use std::str::FromStr;

/// Reduced 64-bit rational (ADR-0006). The denominator is always positive. Checked arithmetic
/// returns `Err` instead of wrapping; intermediates are `i128`, so a result that fits after
/// reduction doesn't overflow spuriously. The operator traits panic on overflow, like `i64`
/// arithmetic in debug builds.
#[derive(Clone, Copy, PartialEq, Eq, Hash, Debug)]
pub struct Rational {
    num: i64,
    den: i64,
}

#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum RationalError {
    Overflow,
    DivideByZero,
}

#[derive(Clone, PartialEq, Eq, Debug)]
pub struct ParseError(pub String);

impl fmt::Display for RationalError {
    fn fmt(&self, f: &mut fmt::Formatter) -> fmt::Result {
        f.write_str(match self {
            RationalError::Overflow => "rational overflow",
            RationalError::DivideByZero => "denominator is zero",
        })
    }
}

impl std::error::Error for RationalError {}

fn gcd(mut a: i128, mut b: i128) -> i128 {
    a = a.abs();
    b = b.abs();
    while b != 0 {
        (a, b) = (b, a % b);
    }
    if a == 0 { 1 } else { a }
}

impl Rational {
    pub const ZERO: Rational = Rational { num: 0, den: 1 };
    pub const ONE: Rational = Rational { num: 1, den: 1 };

    pub fn new(num: i64, den: i64) -> Result<Rational, RationalError> {
        Rational::reduce(num as i128, den as i128)
    }

    pub const fn from_int(n: i64) -> Rational {
        Rational { num: n, den: 1 }
    }

    pub fn num(self) -> i64 {
        self.num
    }

    pub fn den(self) -> i64 {
        self.den
    }

    fn reduce(mut num: i128, mut den: i128) -> Result<Rational, RationalError> {
        if den == 0 {
            return Err(RationalError::DivideByZero);
        }
        if den < 0 {
            num = -num;
            den = -den;
        }
        let g = gcd(num, den);
        let (num, den) = (num / g, den / g);
        Ok(Rational {
            num: i64::try_from(num).map_err(|_| RationalError::Overflow)?,
            den: i64::try_from(den).map_err(|_| RationalError::Overflow)?,
        })
    }

    pub fn checked_add(self, b: Rational) -> Result<Rational, RationalError> {
        let (a, b) = (self.wide(), b.wide());
        Rational::reduce(a.0 * b.1 + b.0 * a.1, a.1 * b.1)
    }

    pub fn checked_sub(self, b: Rational) -> Result<Rational, RationalError> {
        let (a, b) = (self.wide(), b.wide());
        Rational::reduce(a.0 * b.1 - b.0 * a.1, a.1 * b.1)
    }

    pub fn checked_mul(self, b: Rational) -> Result<Rational, RationalError> {
        let (a, b) = (self.wide(), b.wide());
        Rational::reduce(a.0 * b.0, a.1 * b.1)
    }

    pub fn checked_div(self, b: Rational) -> Result<Rational, RationalError> {
        let (a, b) = (self.wide(), b.wide());
        Rational::reduce(a.0 * b.1, a.1 * b.0)
    }

    fn wide(self) -> (i128, i128) {
        (self.num as i128, self.den as i128)
    }

    /// The only lossy conversion; gameplay does it once at load time.
    pub fn to_f64(self) -> f64 {
        self.num as f64 / self.den as f64
    }

    /// Beat of a note row: 4·measure + 4·row/rows (ADR-0006).
    pub fn from_row(measure: i64, row: i64, rows_in_measure: i64) -> Result<Rational, RationalError> {
        let row4 = row.checked_mul(4).ok_or(RationalError::Overflow)?;
        Rational::from_int(4).checked_mul(Rational::from_int(measure))?.checked_add(Rational::new(row4, rows_in_measure)?)
    }

    /// Parses an exact decimal such as "-12.250" or "3". No exponents, no float on the way.
    pub fn parse_decimal(s: &str) -> Result<Rational, ParseError> {
        let err = || ParseError(format!("not a decimal: '{s}'"));
        let t = s.trim();
        let (neg, body) = match t.as_bytes().first() {
            Some(b'-') => (true, &t[1..]),
            Some(b'+') => (false, &t[1..]),
            _ => (false, t),
        };
        let (int, frac) = body.split_once('.').unwrap_or((body, ""));
        if int.is_empty() && frac.is_empty() || !(int.bytes().chain(frac.bytes())).all(|c| c.is_ascii_digit()) {
            return Err(err());
        }
        let mut num: i128 = 0;
        let mut den: i128 = 1;
        for c in int.bytes().chain(frac.bytes()) {
            num = num.checked_mul(10).and_then(|n| n.checked_add((c - b'0') as i128)).ok_or_else(err)?;
        }
        for _ in 0..frac.len() {
            den = den.checked_mul(10).ok_or_else(err)?;
        }
        Rational::reduce(if neg { -num } else { num }, den).map_err(|_| err())
    }

    /// The chart format's `Beat` form: "W" or "W+N/D" with 0 < N < D. W is the floor, so −0.5 is "-1+1/2".
    pub fn to_beat_string(self) -> String {
        let w = self.num.div_euclid(self.den);
        let n = self.num.rem_euclid(self.den);
        if n == 0 { w.to_string() } else { format!("{w}+{n}/{}", self.den) }
    }

    /// Parses the canonical `Beat` form, rejecting anything the writer wouldn't emit.
    pub fn parse_beat(s: &str) -> Result<Rational, ParseError> {
        let err = || ParseError(format!("not a beat: '{s}'"));
        let int = |t: &str, signed: bool| -> Option<i64> {
            let digits = if signed { t.strip_prefix('-').unwrap_or(t) } else { t };
            (!digits.is_empty() && digits.bytes().all(|c| c.is_ascii_digit())).then(|| t.parse().ok()).flatten()
        };
        let Some((w, frac)) = s.split_once('+') else {
            return int(s, true).map(Rational::from_int).ok_or_else(err);
        };
        let (n, d) = frac.split_once('/').ok_or_else(err)?;
        let (w, n, d) = (int(w, true).ok_or_else(err)?, int(n, false).ok_or_else(err)?, int(d, false).ok_or_else(err)?);
        if !(0 < n && n < d) || gcd(n as i128, d as i128) != 1 {
            return Err(err());
        }
        Rational::from_int(w).checked_add(Rational::new(n, d).map_err(|_| err())?).map_err(|_| err())
    }
}

impl fmt::Display for Rational {
    fn fmt(&self, f: &mut fmt::Formatter) -> fmt::Result {
        if self.den == 1 { write!(f, "{}", self.num) } else { write!(f, "{}/{}", self.num, self.den) }
    }
}

impl FromStr for Rational {
    type Err = ParseError;
    fn from_str(s: &str) -> Result<Rational, ParseError> {
        Rational::parse_decimal(s)
    }
}

impl Ord for Rational {
    fn cmp(&self, other: &Rational) -> Ordering {
        (self.num as i128 * other.den as i128).cmp(&(other.num as i128 * self.den as i128))
    }
}

impl PartialOrd for Rational {
    fn partial_cmp(&self, other: &Rational) -> Option<Ordering> {
        Some(self.cmp(other))
    }
}

macro_rules! op {
    ($trait:ident, $method:ident, $checked:ident) => {
        impl $trait for Rational {
            type Output = Rational;
            fn $method(self, b: Rational) -> Rational {
                self.$checked(b).unwrap_or_else(|e| panic!("{e}"))
            }
        }
    };
}
op!(Add, add, checked_add);
op!(Sub, sub, checked_sub);
op!(Mul, mul, checked_mul);
op!(Div, div, checked_div);

impl Neg for Rational {
    type Output = Rational;
    fn neg(self) -> Rational {
        Rational { num: self.num.checked_neg().expect("rational overflow"), den: self.den }
    }
}
