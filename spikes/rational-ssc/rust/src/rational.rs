use std::cmp::Ordering;
use std::fmt;
use std::ops::{Add, Div, Mul, Neg, Sub};

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum RationalError {
    Syntax,
    Range,
    NotReduced,
    Overflow,
    DivideByZero,
}

impl fmt::Display for RationalError {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.write_str(match self {
            Self::Syntax => "syntax error",
            Self::Range => "numerator out of range",
            Self::NotReduced => "fraction not reduced",
            Self::Overflow => "does not fit in 64 bits",
            Self::DivideByZero => "division by zero",
        })
    }
}

impl std::error::Error for RationalError {}

type Result<T> = std::result::Result<T, RationalError>;

/// Reduced 64-bit rational beat (ADR-0006). `den` is positive and `|num| <= i64::MAX`, so
/// negation never overflows. Intermediates are `i128`, so a result that fits after reduction
/// never overflows spuriously; one that doesn't fit is an `Err`.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub struct Rational {
    num: i64,
    den: i64,
}

fn gcd(mut a: i128, mut b: i128) -> i128 {
    while b != 0 {
        (a, b) = (b, a % b);
    }
    if a == 0 { 1 } else { a }
}

impl Rational {
    pub const ZERO: Self = Self { num: 0, den: 1 };
    pub const ONE: Self = Self { num: 1, den: 1 };

    pub fn new(num: i64, den: i64) -> Result<Self> {
        Self::make(num.into(), den.into())
    }

    pub fn from_int(n: i64) -> Result<Self> {
        Self::new(n, 1)
    }

    pub fn num(self) -> i64 {
        self.num
    }

    pub fn den(self) -> i64 {
        self.den
    }

    fn make(mut num: i128, mut den: i128) -> Result<Self> {
        if den == 0 {
            return Err(RationalError::DivideByZero);
        }
        if den < 0 {
            num = -num;
            den = -den;
        }
        let g = gcd(num.abs(), den);
        let (num, den) = (num / g, den / g);
        let max = i64::MAX as i128;
        if num > max || num < -max || den > max {
            return Err(RationalError::Overflow);
        }
        Ok(Self {
            num: num as i64,
            den: den as i64,
        })
    }

    pub fn checked_add(self, o: Self) -> Result<Self> {
        Self::make(
            self.num as i128 * o.den as i128 + o.num as i128 * self.den as i128,
            self.den as i128 * o.den as i128,
        )
    }

    pub fn checked_sub(self, o: Self) -> Result<Self> {
        Self::make(
            self.num as i128 * o.den as i128 - o.num as i128 * self.den as i128,
            self.den as i128 * o.den as i128,
        )
    }

    pub fn checked_mul(self, o: Self) -> Result<Self> {
        Self::make(
            self.num as i128 * o.num as i128,
            self.den as i128 * o.den as i128,
        )
    }

    pub fn checked_div(self, o: Self) -> Result<Self> {
        Self::make(
            self.num as i128 * o.den as i128,
            self.den as i128 * o.num as i128,
        )
    }

    /// The only lossy conversion; gameplay does it once at load time.
    pub fn to_f64(self) -> f64 {
        self.num as f64 / self.den as f64
    }

    /// Beat of a note row: 4·measure + 4·row/rows (ADR-0006).
    pub fn from_row(measure: i64, row: i64, rows: i64) -> Result<Self> {
        if measure < 0 || rows <= 0 || row < 0 || row >= rows {
            return Err(RationalError::Range);
        }
        Self::make(
            4 * measure as i128 * rows as i128 + 4 * row as i128,
            rows.into(),
        )
    }

    /// Parses the canonical chart form `"W"` or `"W+N/D"`, with `0 < N < D` and `gcd(N, D) = 1`.
    pub fn parse(s: &str) -> Result<Self> {
        let (neg, rest) = match s.strip_prefix('-') {
            Some(r) => (true, r),
            None => (false, s),
        };
        let (w, frac) = match rest.split_once('+') {
            Some((w, f)) => (w, Some(f)),
            None => (rest, None),
        };
        if !canonical(w) || (neg && w == "0") {
            return Err(RationalError::Syntax);
        }
        let Some(frac) = frac else {
            let w = digits(w)?;
            return Ok(Self {
                num: if neg { -w } else { w },
                den: 1,
            });
        };
        let (n, d) = frac.split_once('/').ok_or(RationalError::Syntax)?;
        if !canonical(n) || !canonical(d) {
            return Err(RationalError::Syntax);
        }
        let (w, n, d) = (digits(w)?, digits(n)?, digits(d)?);
        if n <= 0 || n >= d {
            return Err(RationalError::Range);
        }
        if gcd(n.into(), d.into()) != 1 {
            return Err(RationalError::NotReduced);
        }
        let num = if neg { -(w as i128) } else { w as i128 } * d as i128 + n as i128;
        if num.unsigned_abs() > i64::MAX as u128 {
            return Err(RationalError::Overflow);
        }
        Ok(Self {
            num: num as i64,
            den: d,
        })
    }

    /// Parses an exact decimal such as `"-12.250"`, `".5"` or `"3."` (StepMania input). No exponent, no float.
    pub fn parse_decimal(s: &str) -> Result<Self> {
        let (neg, s) = match s.as_bytes().first() {
            Some(b'-') => (true, &s[1..]),
            Some(b'+') => (false, &s[1..]),
            _ => (false, s),
        };
        let (ip, fp) = s.split_once('.').unwrap_or((s, ""));
        let all_digits = |t: &str| t.bytes().all(|b| b.is_ascii_digit());
        if !all_digits(ip) || !all_digits(fp) || (ip.is_empty() && fp.is_empty()) {
            return Err(RationalError::Syntax);
        }
        let fp = fp.trim_end_matches('0');
        let (mut num, mut den) = (0i128, 1i128);
        for b in ip.bytes() {
            num = num * 10 + (b - b'0') as i128;
            if num > i64::MAX as i128 {
                return Err(RationalError::Overflow);
            }
        }
        for b in fp.bytes() {
            num = num * 10 + (b - b'0') as i128;
            den *= 10;
            if den > i64::MAX as i128 * 10 {
                return Err(RationalError::Overflow);
            }
        }
        Self::make(if neg { -num } else { num }, den)
    }
}

// "0" or digits without a leading zero.
fn canonical(s: &str) -> bool {
    !s.is_empty() && !(s.starts_with('0') && s.len() > 1) && s.bytes().all(|b| b.is_ascii_digit())
}

fn digits(s: &str) -> Result<i64> {
    s.parse::<i64>().map_err(|_| RationalError::Overflow)
}

/// Canonical chart form: `"W"` or `"W+N/D"`, W = floor, 0 < N < D.
impl fmt::Display for Rational {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        if self.den == 1 {
            return write!(f, "{}", self.num);
        }
        let w = self.num.div_euclid(self.den);
        write!(f, "{}+{}/{}", w, self.num.rem_euclid(self.den), self.den)
    }
}

impl std::str::FromStr for Rational {
    type Err = RationalError;
    fn from_str(s: &str) -> Result<Self> {
        Self::parse(s)
    }
}

impl Ord for Rational {
    fn cmp(&self, o: &Self) -> Ordering {
        (self.num as i128 * o.den as i128).cmp(&(o.num as i128 * self.den as i128))
    }
}

impl PartialOrd for Rational {
    fn partial_cmp(&self, o: &Self) -> Option<Ordering> {
        Some(self.cmp(o))
    }
}

impl Neg for Rational {
    type Output = Self;
    fn neg(self) -> Self {
        Self {
            num: -self.num,
            den: self.den,
        }
    }
}

// Operators panic on overflow, like integer arithmetic in debug builds; use checked_* to recover.
macro_rules! op {
    ($trait:ident, $fn:ident, $checked:ident) => {
        impl $trait for Rational {
            type Output = Self;
            fn $fn(self, o: Self) -> Self {
                self.$checked(o)
                    .unwrap_or_else(|e| panic!("{} {} {}: {e}", self, stringify!($fn), o))
            }
        }
    };
}
op!(Add, add, checked_add);
op!(Sub, sub, checked_sub);
op!(Mul, mul, checked_mul);
op!(Div, div, checked_div);
