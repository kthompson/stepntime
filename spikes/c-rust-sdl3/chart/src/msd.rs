use crate::Rational;

/// One `#NAME:param:param;` tag. `line` is 1-based.
#[derive(Clone, PartialEq, Eq, Debug)]
pub struct MsdTag {
    pub name: String,
    pub params: Vec<String>,
    pub line: usize,
    pub terminated: bool,
}

impl MsdTag {
    pub fn value(&self) -> &str {
        self.params.first().map_or("", String::as_str)
    }

    pub fn is(&self, name: &str) -> bool {
        self.name.eq_ignore_ascii_case(name)
    }
}

/// Tokenizer for the MSD syntax shared by `.sm` and `.ssc`, with StepMania's recovery rules:
/// `//` comments run to end of line, a `#` that is the first non-blank character of a line ends
/// an unterminated value, text between tags is ignored, `\` escapes the next character, and the
/// last value may run to end of file. Works on decoded text; encoding detection (UTF-8,
/// Shift-JIS, Latin-1) is the caller's job.
pub fn tokenize(text: &str) -> Vec<MsdTag> {
    let text = text.strip_prefix('\u{feff}').unwrap_or(text);
    let mut tags = Vec::new();
    let mut param = String::new();
    let mut params: Vec<String> = Vec::new();
    let (mut line, mut tag_line) = (1, 0);
    let (mut in_tag, mut line_start) = (false, true);

    let finish = |tags: &mut Vec<MsdTag>, params: &mut Vec<String>, param: &mut String, tag_line, terminated| {
        params.push(std::mem::take(param));
        let mut it = params.drain(..);
        let name = it.next().unwrap_or_default().trim().to_string();
        let params = it.map(|p| p.trim_matches([' ', '\t', '\n']).to_string()).collect();
        tags.push(MsdTag { name, params, line: tag_line, terminated });
    };

    let mut chars = text.chars().peekable();
    while let Some(c) = chars.next() {
        if c == '/' && chars.peek() == Some(&'/') {
            while chars.peek().is_some_and(|&n| n != '\n') {
                chars.next();
            }
            continue;
        }
        match c {
            '\n' => {
                line += 1;
                line_start = true;
                if in_tag {
                    param.push('\n');
                }
                continue;
            }
            '\r' => continue,
            '#' if line_start || !in_tag => {
                if in_tag {
                    finish(&mut tags, &mut params, &mut param, tag_line, false);
                }
                in_tag = true;
                tag_line = line;
                line_start = false;
                continue;
            }
            _ => {}
        }
        if c != ' ' && c != '\t' {
            line_start = false;
        }
        if !in_tag {
            continue; // stray text between tags
        }
        match c {
            '\\' if chars.peek().is_some() => param.push(chars.next().unwrap()),
            ':' => params.push(std::mem::take(&mut param)),
            ';' => {
                finish(&mut tags, &mut params, &mut param, tag_line, true);
                in_tag = false;
            }
            _ => param.push(c),
        }
    }
    if in_tag {
        finish(&mut tags, &mut params, &mut param, tag_line, false);
    }
    tags
}

/// Parses `beat=value,beat=value` lists such as `#BPMS` exactly, skipping junk entries.
pub fn parse_timing_list(value: &str, warnings: &mut Vec<String>) -> Vec<(Rational, Rational)> {
    value
        .split(',')
        .map(str::trim)
        .filter(|e| !e.is_empty())
        .filter_map(|entry| {
            let parsed = entry
                .split_once('=')
                .and_then(|(b, v)| Some((Rational::parse_decimal(b).ok()?, Rational::parse_decimal(v.split('=').next()?).ok()?)));
            if parsed.is_none() {
                warnings.push(format!("skipped timing entry '{entry}'"));
            }
            parsed
        })
        .collect()
}
