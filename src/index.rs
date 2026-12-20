use crate::Error;
use std::collections::{HashMap, HashSet};
use std::sync::Arc;

pub const MAX_INPUT: usize = 256;
pub const MAX_ROWS: usize = 4096;
pub const MAX_HITS: usize = 5;

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Role {
    Button,
    Link,
    Tab,
    Application,
    Field,
}

/// These cases require the user to choose without bias from a generated hint.
#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Clarification {
    Alternatives,
    SameLabel,
    SharedAlias,
    Refine,
}

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub struct Scope {
    pub surface: u64,
    pub document: u64,
    pub revision: u64,
}

#[derive(Clone, Debug, Eq, PartialEq)]
pub struct Hit {
    pub id: u32,
    pub label: String,
    pub role: Role,
}

#[derive(Clone, Debug)]
pub struct Node {
    hit: Hit,
    aliases: Vec<String>,
    available: bool,
    blocked: bool,
}

impl Node {
    /// A fixture row. Selecting it never activates an external application.
    pub fn new(id: u32, role: Role, label: &str) -> Self {
        Self {
            hit: Hit {
                id,
                role,
                label: label.into(),
            },
            aliases: vec![],
            available: true,
            blocked: false,
        }
    }
    pub fn alias(mut self, label: &str) -> Self {
        self.aliases.push(label.into());
        self
    }
    pub fn hidden_or_disabled(mut self) -> Self {
        self.available = false;
        self
    }
    pub fn blocked(mut self) -> Self {
        self.blocked = true;
        self
    }
}

struct Indexed {
    hit: Hit,
    keys: Vec<String>,
    blocked: bool,
    duplicate_label: bool,
}

struct Index {
    scope: Scope,
    rows: Vec<Indexed>,
}

#[derive(Clone)]
pub struct Scene(Arc<Index>);

fn invalid(s: &str) -> bool {
    s.chars().any(|c| {
        c.is_control()
            || matches!(c,
        '\u{061c}' | '\u{200b}'..='\u{200f}' | '\u{202a}'..='\u{202e}' |
        '\u{2066}'..='\u{2069}' | '\u{feff}')
    })
}

/// Exact UTF-8 scalar matching after lowercase and punctuation folding.
/// No Unicode normalization or transliteration is assumed.
pub(crate) fn fold(text: &str) -> String {
    let mut out = String::with_capacity(text.len());
    let mut space = false;
    for c in text.chars() {
        if c.is_alphanumeric() {
            if space {
                out.push(' ');
            }
            out.extend(c.to_lowercase());
            space = false;
        } else {
            space = !out.is_empty();
        }
    }
    out
}

impl Scene {
    /// Every successful rebuild has a new identity, even when short row IDs are reused.
    pub fn new(scope: Scope, nodes: Vec<Node>) -> Result<Self, Error> {
        if nodes.len() > MAX_ROWS || [scope.surface, scope.document, scope.revision].contains(&0) {
            return Err(Error::InvalidScene);
        }
        let mut ids = HashSet::with_capacity(nodes.len());
        let mut rows: Vec<Indexed> = Vec::with_capacity(nodes.len());
        let mut labels = HashMap::new();
        for node in nodes {
            if node.hit.id == 0 || !ids.insert(node.hit.id) || node.aliases.len() > 6 {
                return Err(Error::InvalidScene);
            }
            if !node.available {
                continue;
            }
            let mut keys = Vec::with_capacity(node.aliases.len() + 1);
            for name in std::iter::once(&node.hit.label).chain(&node.aliases) {
                if name.len() > 96 || invalid(name) {
                    return Err(Error::InvalidScene);
                }
                let key = fold(name);
                if key.is_empty() {
                    return Err(Error::InvalidScene);
                }
                if !keys.contains(&key) {
                    keys.push(key);
                }
            }
            // Mark every eligible duplicate at indexing time, including rows that
            // might not match a later alias or fit in the visible shortlist.
            let duplicate_label = if node.blocked {
                false
            } else if let Some(previous) = labels.insert(keys[0].clone(), rows.len()) {
                rows[previous].duplicate_label = true;
                true
            } else {
                false
            };
            rows.push(Indexed {
                hit: node.hit,
                keys,
                blocked: node.blocked,
                duplicate_label,
            });
        }
        Ok(Self(Arc::new(Index { scope, rows })))
    }

    pub fn scope(&self) -> Scope {
        self.0.scope
    }
    pub fn rows(&self) -> impl Iterator<Item = &Hit> {
        self.0.rows.iter().filter(|n| !n.blocked).map(|n| &n.hit)
    }
    pub(crate) fn verifies(&self, live: &Self, hit: &Hit) -> bool {
        self.same_snapshot(live) && live.rows().any(|r| r == hit)
    }
    pub(crate) fn same_snapshot(&self, other: &Self) -> bool {
        Arc::ptr_eq(&self.0, &other.0)
    }

    /// A shared matching name can be hidden by a stronger prefix on one row.
    /// A unique exact result hides unrelated lower rows and needs no advice.
    fn clarification(
        &self,
        ranked: &[(usize, u8)],
        phrase: &str,
        terms: &[&str],
        truncated: bool,
    ) -> Option<Clarification> {
        let &(first, top) = ranked.first()?;
        if self.0.rows[first].duplicate_label {
            return Some(Clarification::SameLabel);
        }
        if top == 4 && !ranked.get(1).is_some_and(|r| r.1 == 4) {
            return None;
        }
        if ranked.iter().any(|&(i, _)| self.0.rows[i].duplicate_label) {
            return Some(Clarification::SameLabel);
        }
        if truncated {
            return Some(Clarification::Refine);
        }
        for (pos, &(i, _)) in ranked.iter().enumerate() {
            let left = &self.0.rows[i].keys;
            for &(j, _) in &ranked[..pos] {
                let right = &self.0.rows[j].keys;
                if left
                    .iter()
                    .any(|key| right.contains(key) && score(key, phrase, terms) > 0)
                {
                    return Some(Clarification::SharedAlias);
                }
            }
        }
        None
    }

    pub(crate) fn query(&self, raw: &str) -> Result<Ranking, Error> {
        if raw.len() > MAX_INPUT || invalid(raw) {
            return Err(Error::InvalidInput);
        }
        let line = fold(raw);
        let words: Vec<_> = line.split_ascii_whitespace().collect();
        if words.len() > 24 {
            return Err(Error::InvalidInput);
        }
        if words.iter().any(|w| {
            matches!(
                *w,
                "buy"
                    | "pay"
                    | "purchase"
                    | "delete"
                    | "erase"
                    | "remove"
                    | "send"
                    | "submit"
                    | "confirm"
                    | "publish"
                    | "archive"
                    | "transfer"
                    | "install"
                    | "execute"
                    | "run"
                    | "type"
                    | "paste"
                    | "and"
                    | "then"
                    | "cancel"
                    | "stop"
                    | "not"
                    | "never"
            )
        }) {
            return Ok(Ranking::blocked());
        }
        // "No" may correct a named target, but is not itself an activation.
        // Empty segments (including consecutive corrections) fail closed.
        let mut named = false;
        for word in &words {
            match *word {
                "no" if !named => return Ok(Ranking::blocked()),
                "actually" | "no" | "instead" | "or" => named = false,
                "click" | "open" | "focus" | "show" | "find" | "select" | "please" | "the" => (),
                _ => named = true,
            }
        }
        let start = words
            .iter()
            .rposition(|w| matches!(*w, "actually" | "no" | "instead"))
            .map_or(0, |i| i + 1);
        let words = &words[start..];
        let multiple = words.contains(&"or");
        // Preserve the operator even if one clause was empty.
        let mut clarification = multiple.then_some(Clarification::Alternatives);
        let mut best = Vec::<(usize, u8)>::with_capacity(MAX_HITS);
        let mut clauses = Vec::new();
        for clause in words.split(|w| *w == "or") {
            let mut terms = clause
                .iter()
                .copied()
                .filter(|w| !matches!(*w, "please" | "the"))
                .collect::<Vec<_>>();
            if matches!(
                terms.first(),
                Some(&"click" | &"open" | &"focus" | &"show" | &"find" | &"select")
            ) {
                terms.remove(0);
            }
            if terms.is_empty() {
                continue;
            }
            let phrase = terms.join(" ");
            clauses.push(phrase.clone());
            // A short sorted vector keeps query memory independent of the page size.
            let mut ranked: Vec<(usize, u8)> = Vec::with_capacity(MAX_HITS + 1);
            let mut blocked_score = 0;
            let mut truncated = false;
            for (i, row) in self.0.rows.iter().enumerate() {
                let score = row
                    .keys
                    .iter()
                    .map(|k| score(k, &phrase, &terms))
                    .max()
                    .unwrap_or(0);
                if score == 0 {
                    continue;
                }
                if row.blocked {
                    blocked_score = blocked_score.max(score);
                    continue;
                }
                truncated |= ranked.len() == MAX_HITS;
                let entry = ranked.partition_point(|&(_, s)| s >= score);
                if entry < MAX_HITS {
                    ranked.insert(entry, (i, score));
                    ranked.truncate(MAX_HITS);
                }
            }
            if blocked_score > 0 && blocked_score >= ranked.first().map_or(0, |r| r.1) {
                return Ok(Ranking::blocked());
            }
            if !multiple {
                clarification = self.clarification(&ranked, &phrase, &terms, truncated);
            }
            for hit in ranked {
                if best.len() == MAX_HITS {
                    break;
                }
                if !best.iter().any(|(i, _)| *i == hit.0) {
                    best.push(hit);
                }
            }
        }
        let exact = clarification.is_none()
            && best.first().is_some_and(|b| b.1 == 4)
            && !best.get(1).is_some_and(|b| b.1 == 4);
        let hits = best
            .into_iter()
            .map(|(i, _)| self.0.rows[i].hit.clone())
            .collect();
        Ok(Ranking {
            hits,
            exact,
            clarification,
            blocked: false,
            phrase: clauses.join(" or "),
        })
    }
}

pub(crate) struct Ranking {
    pub hits: Vec<Hit>,
    pub exact: bool,
    pub clarification: Option<Clarification>,
    pub blocked: bool,
    pub phrase: String,
}

impl Ranking {
    fn blocked() -> Self {
        Self {
            hits: vec![],
            exact: false,
            clarification: None,
            blocked: true,
            phrase: String::new(),
        }
    }
}

// One substitution, insertion, deletion or adjacent transposition. Suggestions only.
// ASCII bytes avoid invalid UTF-8 slicing; non-ASCII uses exact/prefix matching.
fn near(a: &str, b: &str) -> bool {
    if a.len() < 4 || b.len() < 4 || !a.is_ascii() || !b.is_ascii() || a.len().abs_diff(b.len()) > 1
    {
        return false;
    }
    let (a, b) = if a.len() <= b.len() {
        (a.as_bytes(), b.as_bytes())
    } else {
        (b.as_bytes(), a.as_bytes())
    };
    let n = a.iter().zip(b).take_while(|(x, y)| x == y).count();
    if n == a.len() {
        return true;
    }
    if a.len() < b.len() {
        return a[n..] == b[n + 1..];
    }
    a[n + 1..] == b[n + 1..]
        || (n + 1 < a.len() && a[n] == b[n + 1] && a[n + 1] == b[n] && a[n + 2..] == b[n + 2..])
}

fn score(key: &str, phrase: &str, terms: &[&str]) -> u8 {
    if key == phrase {
        return 4;
    }
    if phrase.len() < 2 {
        return 0;
    }
    if key.starts_with(phrase) {
        return 3;
    }
    let mut parts = key.split_ascii_whitespace();
    if terms
        .iter()
        .all(|term| parts.any(|part| part.starts_with(term)))
    {
        return 2;
    }
    u8::from(near(key, phrase))
}
