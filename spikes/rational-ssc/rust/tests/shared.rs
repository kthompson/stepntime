//! Runs the shared cases in `../cases`, the same files the C# tests load.

use serde_json::Value;
use snt_chart::{Rational, RationalError, describe, digest, tokenize};
use std::path::{Path, PathBuf};

fn spike_root() -> PathBuf {
    Path::new(env!("CARGO_MANIFEST_DIR")).join("..")
}

fn load(file: &str, section: &str) -> Vec<Value> {
    let text = std::fs::read_to_string(spike_root().join("cases").join(file)).unwrap();
    let json: Value = serde_json::from_str(&text).unwrap();
    json[section].as_array().unwrap().clone()
}

fn kind(e: RationalError) -> &'static str {
    match e {
        RationalError::Syntax => "syntax",
        RationalError::Range => "range",
        RationalError::NotReduced => "not_reduced",
        RationalError::Overflow => "overflow",
        RationalError::DivideByZero => "divide_by_zero",
    }
}

fn s(c: &Value, k: &str) -> String {
    c[k].as_str()
        .unwrap_or_else(|| panic!("{k} in {c}"))
        .to_owned()
}

fn i(c: &Value, k: &str) -> i64 {
    c[k].as_i64().unwrap_or_else(|| panic!("{k} in {c}"))
}

/// The std harness has no parameterised tests, so each section runs every case and reports all failures at once.
fn each(file: &str, section: &str, f: impl Fn(&Value) -> Result<(), String>) {
    let cases = load(file, section);
    let failures: Vec<String> = cases
        .iter()
        .filter_map(|c| f(c).err().map(|e| format!("  {c}\n    {e}")))
        .collect();
    assert!(
        failures.is_empty(),
        "{} of {} {section} cases failed:\n{}",
        failures.len(),
        cases.len(),
        failures.join("\n")
    );
}

fn expect(c: &Value, got: Result<Rational, RationalError>) -> Result<(), String> {
    let got = got.map(|r| r.to_string()).map_err(kind);
    let want = match c.get("error") {
        Some(e) => Err(e.as_str().unwrap()),
        None => Ok(s(c, "result")),
    };
    if got.as_ref().map_err(|e| *e) == want.as_ref().map_err(|e| *e) {
        Ok(())
    } else {
        Err(format!("got {got:?}, want {want:?}"))
    }
}

fn check<T: PartialEq + std::fmt::Debug>(got: T, want: T) -> Result<(), String> {
    if got == want {
        Ok(())
    } else {
        Err(format!("got {got:?}, want {want:?}"))
    }
}

#[test]
fn rational_parse() {
    each("rational.json", "parse", |c| {
        match (Rational::parse(&s(c, "input")), c.get("error")) {
            (Err(e), Some(want)) => check(kind(e), want.as_str().unwrap()),
            (Ok(r), None) => {
                check((r.num(), r.den()), (i(c, "num"), i(c, "den")))?;
                check(r.to_string(), s(c, "input"))
            }
            (got, _) => Err(format!("got {got:?}")),
        }
    });
}

#[test]
fn rational_format() {
    each("rational.json", "format", |c| {
        check(
            Rational::new(i(c, "num"), i(c, "den")).map(|r| r.to_string()),
            Ok(s(c, "output")),
        )
    });
}

#[test]
fn rational_new() {
    each("rational.json", "new", |c| {
        let got = Rational::new(i(c, "num"), i(c, "den"))
            .map(|r| (r.num(), r.den()))
            .map_err(kind);
        match c.get("error") {
            Some(e) => check(got, Err(e.as_str().unwrap())),
            None => check(got, Ok((i(c, "result_num"), i(c, "result_den")))),
        }
    });
}

#[test]
fn rational_arith() {
    each("rational.json", "arith", |c| {
        let a = Rational::parse(&s(c, "a")).unwrap();
        let b = c
            .get("b")
            .map(|_| Rational::parse(&s(c, "b")).unwrap())
            .unwrap_or(Rational::ZERO);
        let got = match s(c, "op").as_str() {
            "add" => a.checked_add(b),
            "sub" => a.checked_sub(b),
            "mul" => a.checked_mul(b),
            "div" => a.checked_div(b),
            "neg" => Ok(-a),
            op => return Err(format!("unknown op {op}")),
        };
        expect(c, got)
    });
}

#[test]
fn rational_compare() {
    each("rational.json", "compare", |c| {
        let a = Rational::parse(&s(c, "a")).unwrap();
        let b = Rational::parse(&s(c, "b")).unwrap();
        let want = i(c, "cmp");
        check(a.cmp(&b) as i64, want)?;
        check(b.cmp(&a) as i64, -want)?;
        check(a == b, want == 0)
    });
}

#[test]
fn rational_from_row() {
    each("rational.json", "from_row", |c| {
        expect(
            c,
            Rational::from_row(i(c, "measure"), i(c, "row"), i(c, "rows")),
        )
    });
}

#[test]
fn rational_decimal() {
    each("rational.json", "decimal", |c| {
        expect(c, Rational::parse_decimal(&s(c, "input")))
    });
}

fn hex(b: &[u8]) -> String {
    b.iter().map(|b| format!("{b:02x}")).collect()
}

fn unhex(s: &str) -> Vec<u8> {
    (0..s.len())
        .step_by(2)
        .map(|i| u8::from_str_radix(&s[i..i + 2], 16).unwrap())
        .collect()
}

#[test]
fn tokenize_cases() {
    each("tokenize.json", "tokenize", |c| {
        let input = match c.get("input") {
            Some(v) => v.as_str().unwrap().as_bytes().to_vec(),
            None => unhex(&s(c, "input_hex")),
        };
        let got: Vec<_> = tokenize(&input)
            .iter()
            .map(|t| {
                (
                    hex(&t.name),
                    t.params.iter().map(|p| hex(p)).collect::<Vec<_>>(),
                    t.line as i64,
                    t.terminated,
                )
            })
            .collect();
        let want: Vec<_> = c["tags"]
            .as_array()
            .unwrap()
            .iter()
            .map(|t| {
                let params = match t.get("params") {
                    Some(ps) => ps
                        .as_array()
                        .unwrap()
                        .iter()
                        .map(|p| hex(p.as_str().unwrap().as_bytes()))
                        .collect(),
                    None => t["params_hex"]
                        .as_array()
                        .unwrap()
                        .iter()
                        .map(|p| p.as_str().unwrap().to_owned())
                        .collect(),
                };
                (
                    hex(s(t, "name").as_bytes()),
                    params,
                    i(t, "line"),
                    t["terminated"].as_bool().unwrap(),
                )
            })
            .collect();
        check(got, want)
    });
}

#[test]
fn tokenize_fixtures() {
    each("fixtures.json", "fixtures", |c| {
        let bytes = std::fs::read(spike_root().join("../..").join(s(c, "file")))
            .map_err(|e| e.to_string())?;
        let tags = tokenize(&bytes);
        let want: Vec<&str> = c["tags"]
            .as_array()
            .unwrap()
            .iter()
            .map(|t| t.as_str().unwrap())
            .collect();
        check(
            tags.iter().map(describe).collect::<Vec<_>>(),
            want.iter().map(|s| s.to_string()).collect(),
        )?;
        check(format!("{:016x}", digest(&tags)), s(c, "fnv1a64"))?;
        for ch in c["checks"].as_array().unwrap() {
            let tag = &tags[i(ch, "index") as usize];
            let want: Vec<&str> = ch["params_hex"]
                .as_array()
                .unwrap()
                .iter()
                .map(|p| p.as_str().unwrap())
                .collect();
            check(
                tag.params.iter().map(|p| hex(p)).collect::<Vec<_>>(),
                want.iter().map(|s| s.to_string()).collect(),
            )?;
        }
        Ok(())
    });
}
