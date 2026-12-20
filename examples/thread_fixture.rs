//! One preview and one distinct decision on an inert thread fixture.
//! The host starts a fresh process only after explicit activation and owns the live nonce.
use batto::{
    browser::{Control, Effect, OptedInWindow, Proposal, Snapshot},
    fixture::DEMO_SCOPE,
    Error,
};
use std::io::{self, BufRead, Read, Write};

fn invalid() -> io::Error {
    io::ErrorKind::InvalidData.into()
}
fn line(input: &mut impl BufRead) -> io::Result<String> {
    let mut line = String::new();
    let n = (&mut *input).take(96).read_line(&mut line)?;
    if n == 0 || n == 96 || !line.ends_with('\n') || !line.is_ascii() {
        return Err(invalid());
    }
    line.pop();
    if line.ends_with('\r') {
        line.pop();
    }
    if line.chars().any(|c| c.is_control()) {
        return Err(invalid());
    }
    Ok(line)
}
/// doc:selection:eligible-mask:revision; only 11 and 22 exist, with two editors at most.
fn snapshot(name: &str) -> io::Result<Snapshot> {
    let mut fields = name.split(':');
    let raw_doc = fields.next().ok_or_else(invalid)?;
    let selected = match fields.next() {
        Some("11") => Some(11),
        Some("22") => Some(22),
        Some("0") => None,
        _ => return Err(invalid()),
    };
    let mask = fields.next().ok_or_else(invalid)?.as_bytes();
    if mask.len() != 4 || mask.iter().any(|c| !matches!(c, b'0' | b'1')) {
        return Err(invalid());
    }
    let mut controls = [
        Control::reply(11, 101),
        Control::reply(22, 102),
        Control::editor(103),
        Control::editor(104),
    ];
    for (control, &bit) in controls.iter_mut().zip(mask) {
        control.visible = bit == b'1';
    }
    let mut scope = DEMO_SCOPE;
    scope.document = raw_doc.parse().map_err(|_| invalid())?;
    scope.revision = fields
        .next()
        .ok_or_else(invalid)?
        .parse()
        .map_err(|_| invalid())?;
    if fields.next().is_some() {
        return Err(invalid());
    }
    Snapshot::new(scope, selected, &controls).map_err(|_| invalid())
}
fn tag(effect: Effect) -> io::Result<&'static str> {
    match effect {
        Effect::FocusEditor { control: 103 } => Ok("editor-103"),
        Effect::FocusEditor { control: 104 } => Ok("editor-104"),
        Effect::OpenReply {
            item: 11,
            control: 101,
        } => Ok("reply-11"),
        Effect::OpenReply {
            item: 22,
            control: 102,
        } => Ok("reply-22"),
        _ => Err(invalid()),
    }
}
fn main() -> io::Result<()> {
    let mut input = io::stdin().lock();
    let first = line(&mut input)?;
    let (name, phrase) = first.split_once(' ').ok_or_else(invalid)?;
    let initial = snapshot(name)?;
    let mut gate = OptedInWindow::allow_fixture(&initial);
    let (effect, ticket) = match gate.preview(&initial, phrase).map_err(|_| invalid())? {
        Proposal::Preview(effect, ticket) => (effect, ticket),
        Proposal::Ambiguous => {
            println!("ambiguous");
            return Ok(());
        }
        Proposal::Abstain => {
            println!("abstain");
            return Ok(());
        }
        Proposal::Unsupported => {
            println!("unsupported");
            return Ok(());
        }
    };
    println!("preview {}", tag(effect)?);
    io::stdout().flush()?;
    let decision = line(&mut input)?;
    if decision == "cancel" {
        gate.cancel();
        println!("cancelled");
        return Ok(());
    }
    let supplied = decision.strip_prefix("confirm ").ok_or_else(invalid)?;
    let live = if name == supplied {
        initial.clone()
    } else {
        snapshot(supplied)?
    };
    match gate.confirm(&live, &ticket) {
        Ok(ok) if ok == effect => println!("fixture {}", tag(ok)?),
        Err(Error::SceneChanged) => println!("expired"),
        _ => return Err(invalid()),
    }
    Ok(())
}
