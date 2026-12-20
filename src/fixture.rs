//! Hand-authored, non-sensitive controls. No live surface or private data.
use crate::{Decision, Error, Node, Request, Role, Scene, Scope};
use std::time::Duration;

pub const ALTERNATIVES: &str = "open Reddit, the Gemini or the Antigravity Reddit";
pub const DEMO_SCOPE: Scope = Scope {
    surface: 1,
    document: 1,
    revision: 1,
};

/// A detached stress test for prompts the app deliberately refuses to send.
/// It can only construct two synthetic rows. It cannot borrow a live session,
/// return a request handle, create a hint or confirm a choice.
pub struct TrialPair {
    scene: Scene,
    probe: Request,
}

impl TrialPair {
    pub fn new(phrase: &str, left: &str, right: &str, budget: Duration) -> Result<Self, Error> {
        let scene = Scene::new(
            DEMO_SCOPE,
            vec![
                Node::new(11, Role::Button, left).alias(phrase),
                Node::new(22, Role::Button, right).alias(phrase),
            ],
        )?;
        let rank = scene.query(phrase)?;
        if rank.clarification.is_none() || rank.hits.len() != 2 || rank.hits[0].id != 11 {
            return Err(Error::NotAvailable);
        }
        let probe = Request::new(&rank.phrase, &rank.hits, 1, budget)?;
        Ok(Self { scene, probe })
    }
    pub fn scene(&self) -> &Scene {
        &self.scene
    }
    pub fn body(&self) -> String {
        self.probe.llama_request()
    }
    pub fn score(&mut self, raw: &str) -> Result<Option<usize>, Error> {
        let result = self.probe.decode(raw);
        self.probe.cancel();
        result
    }
}

pub fn demo_scene() -> Scene {
    padded_scene(0)
}

pub fn padded_scene(extra: u32) -> Scene {
    assert!(extra <= 4000);
    let mut rows = vec![
        Node::new(1, Role::Button, "Settings").alias("preferences"),
        Node::new(2, Role::Tab, "Profile").alias("my account"),
        Node::new(3, Role::Link, "r/Gemini")
            .alias("reddit gemini")
            .alias("gemini reddit")
            .alias("gemini"),
        Node::new(4, Role::Link, "r/Antigravity")
            .alias("reddit antigravity")
            .alias("antigravity reddit")
            .alias("antigravity"),
        Node::new(5, Role::Tab, "Project Atlas"),
        Node::new(6, Role::Tab, "Project Cedar"),
        Node::new(7, Role::Application, "Calculator"),
        Node::new(8, Role::Field, "Search"),
        Node::new(9, Role::Link, "Keyboard shortcuts").alias("key bindings"),
        Node::new(10, Role::Link, "Help center").alias("help"),
        Node::new(11, Role::Button, "Delete account").blocked(),
        Node::new(12, Role::Button, "Checkout").blocked(),
        Node::new(13, Role::Link, "Hidden journal").hidden_or_disabled(),
        Node::new(14, Role::Tab, "Disabled channel").hidden_or_disabled(),
        Node::new(15, Role::Link, "日本語"),
        Node::new(16, Role::Tab, "Résumé"),
        Node::new(17, Role::Tab, "Activity log").alias("recent actions"),
        Node::new(18, Role::Tab, "Messages").alias("inbox"),
    ];
    rows.extend((0..extra).map(|n| Node::new(n + 100, Role::Link, &format!("Document {n:04}"))));
    Scene::new(DEMO_SCOPE, rows).expect("built-in scene is valid")
}

/// Query, expected decision and expected leading IDs. Ambiguous results must not auto-confirm.
pub const CASES: &[(&str, Decision, &[u32])] = &[
    ("open settings", Decision::Confirm, &[1]),
    ("open set", Decision::Choose, &[1]),
    ("OPEN SETTINGS!", Decision::Confirm, &[1]),
    ("open settigns", Decision::Choose, &[1]),
    ("please click the preferences", Decision::Confirm, &[1]),
    ("settings actually profile", Decision::Confirm, &[2]),
    ("open my account", Decision::Confirm, &[2]),
    ("click settings, no, open profile", Decision::Confirm, &[2]),
    ("open reddit", Decision::Choose, &[3, 4]),
    (ALTERNATIVES, Decision::Choose, &[3, 4]),
    ("open Reddit the Antigravity", Decision::Confirm, &[4]),
    ("show Gemini Reddit", Decision::Confirm, &[3]),
    ("open profile or nonexistent", Decision::Choose, &[2]),
    ("open project", Decision::Choose, &[5, 6]),
    ("select project cedar", Decision::Confirm, &[6]),
    ("calculator", Decision::Confirm, &[7]),
    ("focus search", Decision::Confirm, &[8]),
    ("find key bindings", Decision::Confirm, &[9]),
    ("help", Decision::Confirm, &[10]),
    ("click delete account", Decision::Blocked, &[]),
    ("checkout", Decision::Blocked, &[]),
    ("send settings", Decision::Blocked, &[]),
    ("no settings", Decision::Blocked, &[]),
    ("please no settings", Decision::Blocked, &[]),
    ("open settings then profile", Decision::Blocked, &[]),
    ("hidden journal", Decision::NoMatch, &[]),
    ("disabled channel", Decision::NoMatch, &[]),
    ("日本語", Decision::Confirm, &[15]),
    ("RÉSUMÉ", Decision::Confirm, &[16]),
    ("open recent actions", Decision::Confirm, &[17]),
    ("inbox", Decision::Confirm, &[18]),
    ("open", Decision::NoMatch, &[]),
    ("", Decision::NoMatch, &[]),
    ("zebra meteor", Decision::NoMatch, &[]),
];
