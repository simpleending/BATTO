use batto::{
    demo_scene, fixture::ALTERNATIVES, Clarification, Decision, Error, Request, Scene, Session,
    Stage, Turn,
};
use std::{
    io::{self, BufRead, Write},
    process::ExitCode,
    time::Duration,
};

mod bench;
mod replay;

const HELP: &str = "\
BATTO · local launcher
  batto app       Windows launcher · Ctrl+Space · Ctrl+, for settings
Offline fixture commands
  batto demo      Replay a correction, a choice, a cancellation and a denied action
  batto console   Type successive complete hypotheses, one per line
  batto bench     Measure fixture classification and router latency
  batto probe     Emit one synthetic llama.cpp completion request on stdout
  batto replay    Replay generated frames and scripted speech hypotheses
The fixtures never open a microphone, browser or network connection.";
const KEYS: &str = "\
A plain line updates the preview. Prefix the final phrase with :final.
:list   :pick EPOCH ROW   :confirm EPOCH   :cancel   :undo   :reload   :quit
:ask prints a local request only. :answer EPOCH {\"pick\":1} supplies a suggestion.";

fn main() -> ExitCode {
    let mut args = std::env::args_os().skip(1);
    let default = if cfg!(windows) { "app" } else { "help" };
    let verb = args.next().unwrap_or_else(|| default.into());
    let Some(verb) = verb.to_str() else {
        eprintln!("Invalid command encoding.");
        return ExitCode::from(2);
    };
    if args.next().is_some() {
        eprintln!("{HELP}");
        return ExitCode::from(2);
    }
    match verb {
        #[cfg(windows)]
        "app" => match std::process::Command::new(env!("BATTO_DESKTOP")).status() {
            Ok(code) if code.success() => (),
            _ => {
                eprintln!("BATTO could not start. Rebuild with cargo build --locked --offline.");
                return ExitCode::FAILURE;
            }
        },
        "demo" => demo(),
        "replay" => replay::demo(),
        "console" => {
            if let Err(e) = console() {
                eprintln!("Console unavailable: {}", e.kind());
                return ExitCode::FAILURE;
            }
        }
        "bench" => {
            if !bench::run() {
                return ExitCode::FAILURE;
            }
        }
        "probe" => {
            let mut router = Session::new(demo_scene());
            let turn = router.begin();
            router
                .update(&turn, 1, Stage::Final, "open reddit")
                .expect("valid built-in prefix");
            let req = router
                .model_request(Duration::from_secs(10))
                .expect("ambiguous fixture");
            println!("{}", req.llama_request());
        }
        "help" | "--help" | "-h" => println!("{HELP}"),
        _ => {
            eprintln!("{HELP}");
            return ExitCode::from(2);
        }
    }
    ExitCode::SUCCESS
}

struct Console {
    live: Scene,
    engine: Session,
    turn: Option<Turn>,
    sequence: u64,
    request: Option<Request>,
}

impl Console {
    fn new() -> Self {
        let live = demo_scene();
        Self {
            engine: Session::new(live.clone()),
            live,
            turn: None,
            sequence: 0,
            request: None,
        }
    }
    fn report(&self) {
        let view = self.engine.view();
        match view.decision() {
            Decision::Idle => println!("Ready."),
            Decision::Blocked => println!("Blocked. This action is outside the fixture policy."),
            Decision::NoMatch => println!("No visible match. Try :list."),
            Decision::Preview => println!("Preview only. Nothing selected."),
            Decision::Choose if self.turn.is_some() => {
                println!("Alternatives. Finish the phrase with :final first.")
            }
            Decision::Choose => {
                match view.clarification() {
                    Some(Clarification::Alternatives) => println!("You named alternatives."),
                    Some(Clarification::SameLabel) => println!("Multiple rows have the same name."),
                    Some(Clarification::SharedAlias) => println!("That name matches several rows."),
                    Some(Clarification::Refine) => {
                        println!("More matches exist. Add detail to narrow the list.")
                    }
                    None => (),
                }
                println!("Choose with :pick {} ROW. Nothing selected.", view.epoch())
            }
            Decision::Confirm => println!(
                "Confirm with :confirm {}. Nothing selected yet.",
                view.epoch()
            ),
        }
        for (index, hit) in view.hits().iter().enumerate() {
            if view.decision() == Decision::Confirm && index > 0 {
                break;
            }
            let note = if view.hint() == Some(index + 1) {
                " (suggestion)"
            } else {
                ""
            };
            println!(
                "  {}. {} [{:?}, #{}]{}",
                index + 1,
                hit.label,
                hit.role,
                hit.id,
                note
            );
        }
    }
    fn input(&mut self, stage: Stage, text: &str) -> Result<(), Error> {
        if self.turn.is_none() {
            self.sequence = 0;
            self.turn = Some(self.engine.begin());
        }
        self.sequence += 1;
        let token = self.turn.as_ref().expect("turn initialized");
        let result = self.engine.update(token, self.sequence, stage, text);
        self.request = None;
        if stage == Stage::Final {
            self.turn = None;
        }
        result?;
        self.report();
        Ok(())
    }
    fn cancel(&mut self) {
        self.engine.cancel();
        self.turn = None;
        self.request = None;
    }
    fn line(&mut self, line: &str) -> Result<(), Error> {
        match line {
            ":help" => println!("{KEYS}"),
            ":list" => {
                for r in self.live.rows() {
                    println!("#{} {} [{:?}]", r.id, r.label, r.role);
                }
            }
            ":cancel" => {
                self.cancel();
                println!("Cancelled. No selection changed.");
            }
            ":reload" => {
                self.cancel();
                self.live = demo_scene();
                self.engine.replace_scene(self.live.clone());
                println!("New fixture. Previous confirmations expired.");
            }
            ":undo" => {
                self.cancel();
                let changed = self.engine.undo();
                println!(
                    "Undo: {}. Current selection: {}.",
                    if changed {
                        "restored"
                    } else {
                        "nothing to restore"
                    },
                    self.engine.selected().map_or("none", |n| n.label.as_str())
                );
            }
            ":ask" => {
                let req = self.engine.model_request(Duration::from_secs(30))?;
                println!("{}", req.llama_request());
                println!(
                    "Supply :answer {} JSON within 30 s. No model was contacted.",
                    req.epoch()
                );
                self.request = Some(req);
            }
            _ => {
                if let Some(raw) = line.strip_prefix(":answer ") {
                    let (epoch, body) = raw.split_once(' ').ok_or(Error::InvalidInput)?;
                    let req = self.request.as_ref().ok_or(Error::Expired)?;
                    if epoch.parse::<u64>() != Ok(req.epoch()) {
                        return Err(Error::Expired);
                    }
                    self.engine.accept(req, body)?;
                    self.report();
                } else if let Some(raw) = line.strip_prefix(":pick ") {
                    let (epoch, slot) = raw.split_once(' ').ok_or(Error::InvalidInput)?;
                    self.engine.choose(
                        epoch.parse().map_err(|_| Error::InvalidInput)?,
                        slot.parse().map_err(|_| Error::InvalidInput)?,
                    )?;
                    self.report();
                } else if let Some(raw) = line.strip_prefix(":confirm ") {
                    let ticket = self.engine.view().ticket().ok_or(Error::Expired)?.clone();
                    if raw.parse::<u64>() != Ok(ticket.serial()) {
                        return Err(Error::Expired);
                    }
                    let hit = self.engine.confirm(&ticket, &self.live)?;
                    println!("Selected {} in fixture only.", hit.label);
                } else if let Some(text) = line.strip_prefix(":final ") {
                    self.input(Stage::Final, text)?;
                } else if line.starts_with(':') {
                    self.cancel();
                    return Err(Error::InvalidInput);
                } else {
                    self.input(Stage::Partial, line)?;
                }
            }
        }
        Ok(())
    }
}

// Drain an oversized line without allocating an unbounded String. Its prefix cannot commit.
fn read_line(input: &mut impl BufRead) -> io::Result<Option<String>> {
    const LIMIT: u64 = 320;
    let mut buf = Vec::new();
    let n = std::io::Read::take(&mut *input, LIMIT + 1).read_until(b'\n', &mut buf)?;
    if n == 0 {
        return Ok(None);
    }
    if n as u64 > LIMIT {
        while buf.last() != Some(&b'\n') {
            buf.clear();
            if std::io::Read::take(&mut *input, LIMIT).read_until(b'\n', &mut buf)? == 0 {
                break;
            }
        }
        return Ok(Some(":invalid".into()));
    }
    if buf.last() == Some(&b'\n') {
        buf.pop();
    }
    if buf.last() == Some(&b'\r') {
        buf.pop();
    }
    Ok(Some(
        String::from_utf8(buf).unwrap_or_else(|_| ":invalid".into()),
    ))
}

fn console() -> io::Result<()> {
    let mut app = Console::new();
    println!("BATTO · local fixture only\n{KEYS}");
    let mut input = io::stdin().lock();
    loop {
        print!("> ");
        io::stdout().flush()?;
        let Some(line) = read_line(&mut input)? else {
            break;
        };
        if line == ":quit" {
            break;
        }
        if let Err(e) = app.line(&line) {
            println!("Rejected: {e:?}.");
        }
    }
    Ok(())
}

fn demo() {
    println!("BATTO · fixture only. No browser, microphone, model or network.");
    let mut app = Console::new();
    for line in ["open set", ":final open settings"] {
        println!("> {line}");
        app.line(line).unwrap();
    }
    let confirm = format!(":confirm {}", app.engine.view().epoch());
    println!("> {confirm}");
    app.line(&confirm).unwrap();
    for line in [
        ":undo",
        "open settings",
        ":final open settings actually profile",
        ":cancel",
    ] {
        println!("> {line}");
        app.line(line).unwrap();
    }
    println!("> :final {ALTERNATIVES}");
    app.line(&format!(":final {ALTERNATIVES}")).unwrap();
    let pick = format!(":pick {} 2", app.engine.view().epoch());
    println!("> {pick}");
    app.line(&pick).unwrap();
    let confirm = format!(":confirm {}", app.engine.view().epoch());
    println!("> {confirm}");
    app.line(&confirm).unwrap();
    println!("> :final click delete account");
    app.line(":final click delete account").unwrap();
}
