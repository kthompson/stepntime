use crate::MsdTag;

/// `NAME@line/params`, with a trailing `!` when the tag had no `;`.
pub fn describe(t: &MsdTag) -> String {
    let name: String = t.name.iter().map(|&b| b as char).collect(); // Latin-1
    format!(
        "{name}@{}/{}{}",
        t.line,
        t.params.len(),
        if t.terminated { "" } else { "!" }
    )
}

/// FNV-1a 64 over every name and param byte, with 0x00 after each field and 0x01 after each tag.
pub fn digest<'a>(tags: impl IntoIterator<Item = &'a MsdTag>) -> u64 {
    let mut h: u64 = 0xcbf29ce484222325;
    let mut add = |b: u8| h = (h ^ b as u64).wrapping_mul(0x100000001b3);
    for t in tags {
        t.name.iter().for_each(|&b| add(b));
        add(0);
        for p in &t.params {
            p.iter().for_each(|&b| add(b));
            add(0);
        }
        add(1);
    }
    h
}
