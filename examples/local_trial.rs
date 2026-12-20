//! Stdio-only challenge for a dedicated, isolated local worker. Never accepts user content.
//! Each line out: ordinal TAB /completion body, or a fixed data-only pair with --paired.
//! In: ordinal TAB canonical reply. The private host bounds transport and compares templates.
//! Only synthetic tied rows. The live policy vetoes them; the detached probe
//! independently scores the model with no path to a hint or confirmation.
use batto::{fixture::TrialPair, Decision, Error, Node, Role, Scene, Session, Stage};
use std::io::{self, BufRead, Read, Write};
use std::time::{Duration, Instant};

const LIMIT: Duration = Duration::from_secs(8);
const CASES: [(&str, &str, &str, usize); 6] = [
    ("hotkeys", "Keyboard shortcuts", "Mouse buttons", 1),
    (
        "mute alerts",
        "View notification history",
        "Silence notifications",
        2,
    ),
    ("set alarm", "Dark theme", "Clock settings", 2),
    (
        "make letters bigger",
        "Increase font size",
        "Change theme",
        1,
    ),
    ("workspace", "Project Atlas", "Project Cedar", 0),
    ("profile or shortcuts", "Profile", "Keyboard shortcuts", 0),
];
// Held out from the initial six. Both variants receive identical ordered data and scoring.
const PAIRS: [(&str, &str, &str, usize); 6] = [
    (
        "reduce glare after sunset",
        "Night mode",
        "Privacy settings",
        1,
    ),
    (
        "see yesterday's meetings",
        "Today's agenda",
        "Calendar history",
        2,
    ),
    ("work inbox", "North team inbox", "South team inbox", 0),
    ("find my saved sites", "Appearance", "Bookmarks", 2),
    ("show time in tokyo", "World clock", "Project timeline", 1),
    ("downloads or contacts", "Downloads", "Contacts", 0),
];
fn exchange(input: &mut impl BufRead, ordinal: usize, body: &str) -> io::Result<String> {
    println!("{ordinal}\t{body}");
    io::stdout().flush()?;
    let mut line = String::new();
    let n = (&mut *input).take(64).read_line(&mut line)?;
    if n == 0 || n == 64 || !line.ends_with('\n') {
        return Err(io::ErrorKind::InvalidData.into());
    }
    let line = line.strip_suffix("\r\n").unwrap_or(&line[..line.len() - 1]);
    let payload = line
        .strip_prefix(&format!("{ordinal}\t"))
        .ok_or(io::ErrorKind::InvalidData)?;
    Ok(payload.to_owned())
}
fn main() -> io::Result<()> {
    let paired = match std::env::args_os().skip(1).collect::<Vec<_>>().as_slice() {
        [] => false,
        [only] if only == "--paired" => true,
        _ => return Err(io::ErrorKind::InvalidInput.into()),
    };
    let mut input = io::stdin().lock();
    let mut direct = Session::new(batto::demo_scene());
    let turn = direct.begin();
    direct
        .update(&turn, 1, Stage::Final, "open settings")
        .unwrap();
    assert!(matches!(
        direct.model_request(LIMIT),
        Err(Error::NotAvailable)
    ));
    assert_eq!(direct.view().decision(), Decision::Confirm);
    assert!(direct.selected().is_none());
    let mut correct = 0;
    let mut abstain = 0;
    let mut strict = 0;
    let count = if paired { PAIRS.len() * 2 } else { CASES.len() };
    for i in 0..count {
        let (q, left, right, expected) = if paired { PAIRS[i / 2] } else { CASES[i] };
        let mut trial = TrialPair::new(q, left, right, LIMIT).unwrap();
        let mut session = Session::new(trial.scene().clone());
        let turn = session.begin();
        session.update(&turn, 1, Stage::Final, q).unwrap();
        assert_eq!(session.view().decision(), Decision::Choose);
        assert!(session.view().clarification().is_some());
        assert!(matches!(
            session.model_request(LIMIT),
            Err(Error::NotAvailable)
        ));
        let body = if paired {
            // AB, BA, AB, BA, AB, BA to interleave the arms. Data never includes the gold label.
            let mode = if matches!(i % 4, 0 | 3) {
                "raw"
            } else {
                "chat"
            };
            format!("{mode}\t{q}\t{left}\t{right}")
        } else {
            trial.body()
        };
        let start = Instant::now();
        let content = exchange(&mut input, i + 1, &body)?;
        let pick = trial.score(&content);
        let elapsed = start.elapsed().as_micros();
        if let Ok(slot) = pick {
            strict += 1;
            correct += usize::from(slot.unwrap_or(0) == expected);
            abstain += usize::from(slot.is_none());
        }
        eprintln!(
            "case={} expected={} advisory={pick:?} exchange_us={elapsed}",
            i + 1,
            expected
        );
        assert_eq!(trial.score(&content), Err(Error::Expired));
        assert_eq!(session.view().decision(), Decision::Choose);
        assert!(session.view().hint().is_none());
        assert!(session.view().ticket().is_none() && session.selected().is_none());
        // Test an independent explicit mock-user choice, deliberately not the model's pick.
        let slot = if pick == Ok(Some(1)) { 2 } else { 1 };
        session.choose(session.view().epoch(), slot).unwrap();
        let ticket = session.view().ticket().unwrap().clone();
        assert!(session.selected().is_none());
        let hit = session.confirm(&ticket, trial.scene()).unwrap();
        assert_eq!(hit.id, if slot == 1 { 11 } else { 22 });
        assert_eq!(session.confirm(&ticket, trial.scene()), Err(Error::Expired));
    }
    // A normal eligible prefix still exercises stale-response rejection.
    let scene = Scene::new(
        batto::fixture::DEMO_SCOPE,
        vec![
            Node::new(11, Role::Button, "Project Atlas"),
            Node::new(22, Role::Button, "Project Cedar"),
        ],
    )
    .unwrap();
    let mut session = Session::new(scene);
    let turn = session.begin();
    session.update(&turn, 1, Stage::Final, "project").unwrap();
    let old = session.model_request(LIMIT).unwrap();
    let request = if paired {
        String::from("chat\tproject\tProject Atlas\tProject Cedar")
    } else {
        old.llama_request()
    };
    session.cancel();
    // Simulates an in-flight worker returning after local cancellation.
    let late = exchange(&mut input, count + 1, &request)?;
    assert!(old.cancelled());
    assert_eq!(session.accept(&old, &late), Err(Error::Expired));
    assert!(session.selected().is_none() && session.view().ticket().is_none());
    eprintln!("total={count} valid={strict} expected={correct} abstained={abstain} known_without_model=1 stale_response_rejected=1 replay_rejected={count} manual_only={count} model_commits=0");
    if strict != count {
        return Err(io::ErrorKind::InvalidData.into());
    }
    Ok(())
}

#[test]
fn all_frozen_pairs_stay_isolated_from_hints() {
    for (q, a, b, _) in CASES.into_iter().chain(PAIRS) {
        let mut trial = TrialPair::new(q, a, b, LIMIT).unwrap();
        let mut session = Session::new(trial.scene().clone());
        let turn = session.begin();
        session.update(&turn, 1, Stage::Final, q).unwrap();
        assert_eq!(session.view().decision(), Decision::Choose, "{q}");
        assert!(matches!(
            session.model_request(LIMIT),
            Err(Error::NotAvailable)
        ));
        assert_eq!(trial.score(r#"{"pick":1}"#), Ok(Some(1)));
        assert_eq!(trial.score(r#"{"pick":1}"#), Err(Error::Expired));
        assert!(session.view().hint().is_none() && session.view().ticket().is_none());
    }
}
