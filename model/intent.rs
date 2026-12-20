//! Local Model2Vec inference over one request and its permitted, numbered choices.
//! The process receives no handles or executable paths and can only return a row.
use std::{
    collections::HashMap,
    io::{self, Read},
};

const DIM: usize = 256;
const WEIGHTS: &[u8] = include_bytes!(concat!(env!("BATTO_MODEL_DIR"), "/model.safetensors"));
const VOCAB: &str = include_str!(concat!(env!("BATTO_MODEL_DIR"), "/vocab.txt"));

fn encode(text: &str, vocab: &HashMap<&str, usize>) -> [f32; DIM] {
    let mut out = [0.0; DIM];
    for word in text
        .split(|ch: char| !ch.is_ascii_alphanumeric())
        .filter(|s| !s.is_empty())
    {
        let mut start = 0;
        while start < word.len() {
            let Some((end, id)) = (start + 1..=word.len()).rev().find_map(|end| {
                let part = &word[start..end];
                let id = if start == 0 {
                    vocab.get(part)
                } else {
                    vocab.get(format!("##{part}").as_str())
                };
                id.map(|id| (end, *id))
            }) else {
                break;
            };
            // Header length and layout fixed by the model digest checked during packaging.
            let at = 88 + id * 4 * DIM;
            for (dest, bytes) in out
                .iter_mut()
                .zip(WEIGHTS[at..at + 4 * DIM].chunks_exact(4))
            {
                *dest += f32::from_le_bytes(bytes.try_into().unwrap());
            }
            start = end;
        }
    }
    let length = out.iter().map(|x| x * x).sum::<f32>().sqrt();
    if length > 0.0 {
        for x in &mut out {
            *x /= length;
        }
    }
    out
}

fn select(input: &str) -> Option<(usize, f32)> {
    if !input.is_ascii() || input.len() > 8192 {
        return None;
    }
    let mut lines = input.lines();
    let request = lines.next()?;
    if request.len() > 160 || request.len() < 3 {
        return None;
    }
    let vocab: HashMap<_, _> = VOCAB.lines().enumerate().map(|(id, s)| (s, id)).collect();
    let query = encode(request, &vocab);
    let (mut first, mut second, mut winner) = (0.0, 0.0, 0);
    for (id, label) in lines.enumerate() {
        if id >= 100 || label.len() > 100 || label.is_empty() {
            return None;
        }
        let score = encode(label, &vocab)
            .iter()
            .zip(query)
            .map(|(a, b)| a * b)
            .sum::<f32>();
        if score > first {
            second = first;
            first = score;
            winner = id;
        } else if score > second {
            second = score;
        }
    }
    (first >= 0.38 && first - second >= 0.125).then_some((winner, first))
}

fn main() -> io::Result<()> {
    let mut input = String::new();
    io::stdin().take(8193).read_to_string(&mut input)?;
    if let Some((id, score)) = select(&input.to_ascii_lowercase()) {
        println!("{id} {:.0}", score * 1000.0)
    } else {
        println!("-")
    }
    Ok(())
}

#[test]
fn live_labels_only() {
    assert_eq!(WEIGHTS.len(), 30236760);
    assert_eq!(VOCAB.lines().count(), 29528);
    for (intent, target) in [
        (
            "where do i change notifications",
            "notification preferences",
        ),
        ("i want to crop this picture", "crop image"),
        ("get me the weekly report", "weekly reports"),
        ("can we adjust the track volume", "audio track volume"),
        ("i need to do some math", "calculator arithmetic math"),
        ("show me the available colors", "color palette"),
    ] {
        assert_eq!(
            select(&format!("{intent}\nimport project\n{target}\nnext page")).map(|v| v.0),
            Some(1)
        );
        assert_eq!(select(&format!("{intent}\n{target}\n{target}")), None);
    }
    assert_eq!(
        select("who won the world series\ninvoice totals\nwarehouse\nopen notepad"),
        None
    );
    assert_eq!(select("zoom out a bit\nzoom\nzoom out"), None);
    assert_eq!(
        select("open the team calendar\ndesign team calendar\nsales team calendar\nhome\nsettings"),
        None
    );
    assert_eq!(
        select("where do i pick a different microphone\naudio input\nspeakers\ncamera\nkeyboard")
            .map(|v| v.0),
        Some(0)
    );
}
