/// One `#NAME:param:...;` tag. Name and params are raw bytes: the tokenizer doesn't decode
/// text, because `.sm` files can be UTF-8, Shift-JIS or Latin-1. `line` is the 1-based line of
/// the `#`. `terminated` is false when the tag was recovered without its `;`.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct MsdTag {
    pub name: Vec<u8>,
    pub params: Vec<Vec<u8>>,
    pub line: u32,
    pub terminated: bool,
}

/// Tokenizer for the MSD syntax of `.sm` and `.ssc`, with StepMania's recovery rules
/// (`MsdFile.cpp`): `//` comments run to end of line, even inside values; a `#` that is the
/// first non-blank byte of a line ends an unterminated value; text between tags is ignored;
/// `\` escapes the next byte; the last value may run to end of file. A leading UTF-8 BOM is
/// skipped and CR bytes are dropped. Names and params are trimmed of blanks and LF.
pub fn tokenize(s: &[u8]) -> Vec<MsdTag> {
    let mut tags = Vec::new();
    let mut param = Vec::with_capacity(64);
    let mut params: Vec<Vec<u8>> = Vec::new();
    let mut i = if s.starts_with("\u{feff}".as_bytes()) {
        3
    } else {
        0
    };
    let (mut line, mut tag_line) = (1u32, 0u32);
    let (mut in_tag, mut line_start) = (false, true);

    let mut finish =
        |params: &mut Vec<Vec<u8>>, param: &mut Vec<u8>, line: u32, terminated: bool| {
            params.push(trim(param));
            param.clear();
            let mut it = params.drain(..);
            let name = it.next().unwrap_or_default();
            tags.push(MsdTag {
                name,
                params: it.collect(),
                line,
                terminated,
            });
        };

    while i < s.len() {
        let c = s[i];
        if c == b'/' && s.get(i + 1) == Some(&b'/') {
            i = s[i..]
                .iter()
                .position(|&b| b == b'\n')
                .map_or(s.len(), |n| i + n);
            continue;
        }
        match c {
            b'\n' => {
                line += 1;
                line_start = true;
                if in_tag {
                    param.push(c);
                }
                i += 1;
                continue;
            }
            b'\r' => {
                i += 1;
                continue;
            }
            b'#' if line_start || !in_tag => {
                if in_tag {
                    finish(&mut params, &mut param, tag_line, false);
                }
                in_tag = true;
                tag_line = line;
                line_start = false;
                i += 1;
                continue;
            }
            _ => {}
        }
        if c != b' ' && c != b'\t' {
            line_start = false;
        }
        if !in_tag {
            // Outside a tag StepMania skips an escaped byte too, so "\#" doesn't start one.
            if c == b'\\' && s.get(i + 1) == Some(&b'\n') {
                line += 1;
            }
            i += if c == b'\\' { 2 } else { 1 };
            continue;
        }
        match c {
            b'\\' => {
                if let Some(&next) = s.get(i + 1) {
                    param.push(next);
                    if next == b'\n' {
                        line += 1;
                    }
                }
                i += 2;
            }
            b':' => {
                params.push(trim(&param));
                param.clear();
                i += 1;
            }
            b';' => {
                finish(&mut params, &mut param, tag_line, true);
                in_tag = false;
                i += 1;
            }
            _ => {
                param.push(c);
                i += 1;
            }
        }
    }
    if in_tag {
        finish(&mut params, &mut param, tag_line, false);
    }
    tags
}

fn trim(b: &[u8]) -> Vec<u8> {
    let blank = |c: &u8| matches!(c, b' ' | b'\t' | b'\n');
    let start = b.iter().position(|c| !blank(c)).unwrap_or(b.len());
    let end = b.iter().rposition(|c| !blank(c)).map_or(start, |e| e + 1);
    b[start..end].to_vec()
}
