//! `bench dump` prints the fixture summaries for cases/fixtures.json; `bench` runs the benchmark.

use snt_chart::{Rational, describe, digest, tokenize};
use std::hint::black_box;
use std::path::Path;
use std::time::Instant;

fn main() {
    let root = Path::new(env!("CARGO_MANIFEST_DIR")).join("../../..");
    let pack = root.join("tests/fixtures/stepmania/SntFixtures");
    let mut dirs: Vec<_> = std::fs::read_dir(&pack)
        .unwrap()
        .map(|e| e.unwrap().path())
        .filter(|p| p.is_dir())
        .collect();
    dirs.sort();
    let files: Vec<_> = dirs
        .iter()
        .map(|d| {
            std::fs::read_dir(d)
                .unwrap()
                .map(|e| e.unwrap().path())
                .find(|p| matches!(p.extension().and_then(|e| e.to_str()), Some("sm" | "ssc")))
                .unwrap()
        })
        .collect();

    if std::env::args().nth(1).as_deref() == Some("dump") {
        for f in &files {
            let tags = tokenize(&std::fs::read(f).unwrap());
            println!(
                "{} {:016x}",
                f.strip_prefix(&root).unwrap().display(),
                digest(&tags)
            );
            println!(
                "{}",
                tags.iter().map(describe).collect::<Vec<_>>().join(" ")
            );
        }
        return;
    }

    let data: Vec<Vec<u8>> = files.iter().map(|f| std::fs::read(f).unwrap()).collect();
    let bytes: usize = data.iter().map(Vec::len).sum();
    let snaps = [4, 8, 12, 16, 20, 24, 28, 32, 48, 64, 96, 192];
    let beats: Vec<Rational> = (0..200)
        .flat_map(|m| {
            snaps.iter().flat_map(move |&rows| {
                (0..rows).map(move |r| Rational::from_row(m, r, rows).unwrap())
            })
        })
        .collect();
    let strings: Vec<String> = beats.iter().map(Rational::to_string).collect();

    report("tokenize fixtures", bytes, "MB/s", || {
        data.iter()
            .map(|d| tokenize(black_box(d)).len() as i64)
            .sum()
    });
    report("parse beat", strings.len(), "ns/op", || {
        strings
            .iter()
            .map(|s| Rational::parse(black_box(s)).unwrap().den())
            .sum()
    });
    report("format beat", beats.len(), "ns/op", || {
        beats
            .iter()
            .map(|b| black_box(b).to_string().len() as i64)
            .sum()
    });
    report("sub+add+cmp", beats.len(), "ns/op", || {
        let mut sum = Rational::ZERO;
        let mut n = 0;
        for w in black_box(&beats).windows(2) {
            let d = w[1] - w[0];
            sum = sum + d;
            if d < Rational::ZERO {
                n += 1;
            }
        }
        n + sum.den()
    });
}

fn report(name: &str, units: usize, unit: &str, body: impl Fn() -> i64) {
    let mut sink = 0i64;
    let start = Instant::now();
    let mut iters = 0;
    while start.elapsed().as_millis() < 500 {
        sink = sink.wrapping_add(body());
        iters += 1;
    }
    let mut times: Vec<f64> = (0..7)
        .map(|_| {
            let t = Instant::now();
            for _ in 0..iters {
                sink = sink.wrapping_add(body());
            }
            t.elapsed().as_secs_f64() / iters as f64
        })
        .collect();
    times.sort_by(f64::total_cmp);
    let t = times[times.len() / 2];
    let v = if unit == "MB/s" {
        units as f64 / t / 1e6
    } else {
        t / units as f64 * 1e9
    };
    println!(
        "{name:<20} {v:>10.1} {unit}  (median of 7, {iters} iters/run, sink {})",
        black_box(sink) % 10
    );
}
