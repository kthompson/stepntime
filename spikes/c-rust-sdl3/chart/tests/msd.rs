// The same cases as (b)'s MsdTokenizerTests.cs, against tests/fixtures/stepmania.
use std::path::{Path, PathBuf};

use chart::{MsdTag, Rational, parse_timing_list, tokenize};

fn pack() -> PathBuf {
    let mut dir = Path::new(env!("CARGO_MANIFEST_DIR")).to_path_buf();
    while !dir.join("tests/fixtures/stepmania/SntFixtures").is_dir() {
        assert!(dir.pop(), "fixture pack not found");
    }
    dir.join("tests/fixtures/stepmania/SntFixtures")
}

// Latin-1 keeps every byte; encoding detection isn't part of the tokenizer.
fn latin1(path: &Path) -> String {
    std::fs::read(path).unwrap().into_iter().map(char::from).collect()
}

fn load(song: &str) -> Vec<MsdTag> {
    let dir = pack().join(song);
    let file = std::fs::read_dir(&dir)
        .unwrap()
        .map(|e| e.unwrap().path())
        .find(|p| p.extension().is_some_and(|e| e == "sm" || e == "ssc"))
        .unwrap();
    tokenize(&latin1(&file))
}

fn one<'a>(tags: &'a [MsdTag], name: &str) -> &'a MsdTag {
    let found: Vec<_> = tags.iter().filter(|t| t.name == name).collect();
    assert_eq!(found.len(), 1, "{name}");
    found[0]
}

#[test]
fn tokenizes_every_fixture() {
    for entry in std::fs::read_dir(pack()).unwrap() {
        let song = entry.unwrap().file_name().into_string().unwrap();
        let tags = load(&song);
        assert!(tags.iter().any(|t| t.is("TITLE")), "{song}");
        assert!(tags.iter().any(|t| t.is("NOTES") || t.is("NOTEDATA")), "{song}");
    }
}

#[test]
fn recovers_malformed_tags() {
    let text = std::fs::read_to_string(pack().join("10-malformed-tags/10-malformed-tags.ssc")).unwrap();
    let tags = tokenize(&text);
    let titles: Vec<_> = tags.iter().filter(|t| t.name == "TITLE").map(MsdTag::value).collect();
    assert_eq!(titles, ["10 Wrong Title", "10 Malformed Tags"]);
    let subtitle: Vec<_> = tags.iter().filter(|t| t.is("SUBTITLE")).collect();
    assert_eq!(subtitle.len(), 1);
    assert_eq!(subtitle[0].value(), "lowercase tag name");
    assert_eq!(one(&tags, "ARTIST").value(), "StepNTime Fixtures");
    assert!(one(&tags, "ANOTHERUNKNOWN").params.is_empty());
    assert_eq!(one(&tags, "OFFSET").value(), "");
    assert_eq!(one(&tags, "BPMS").value(), "0.000=110.000");
    assert!(!tags.iter().any(|t| t.name.contains("stray")));
}

#[test]
fn unterminated_values_end_at_next_tag_line_or_eof() {
    let tags = load("09-malformed-missing-semicolon");
    let subtitle = one(&tags, "SUBTITLE");
    assert_eq!(subtitle.value(), "unterminated tags");
    assert!(!subtitle.terminated);
    assert_eq!(one(&tags, "OFFSET").value(), "0.000");
    let last = tags.last().unwrap();
    assert_eq!(last.name, "NOTES");
    assert!(!last.terminated);
    assert_eq!(last.params.len(), 6);
}

#[test]
fn parses_timing_lists_exactly() {
    let mut warnings = Vec::new();
    let bpms = parse_timing_list("0.000=120.000, 28.500=60.5,junk,4=", &mut warnings);
    let r = |n, d| Rational::new(n, d).unwrap();
    assert_eq!(bpms, [(Rational::ZERO, Rational::from_int(120)), (r(57, 2), r(121, 2))]);
    assert_eq!(warnings.len(), 2);
}
