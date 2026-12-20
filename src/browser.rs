//! Isolated, extension-free accessibility fixture. No native handles, selectors or input injection.
use crate::{Decision, Error, Node, Role, Scene, Scope, Session, Stage, Ticket};

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Effect {
    FocusEditor { control: u32 },
    OpenReply { item: u32, control: u32 },
}

#[derive(Clone, Copy)]
pub struct Control {
    pub effect: Effect,
    pub visible: bool,
    pub enabled: bool,
}

impl Control {
    pub fn editor(id: u32) -> Self {
        Self {
            effect: Effect::FocusEditor { control: id },
            visible: true,
            enabled: true,
        }
    }
    pub fn reply(item: u32, id: u32) -> Self {
        Self {
            effect: Effect::OpenReply { item, control: id },
            visible: true,
            enabled: true,
        }
    }
}

/// Every observed navigation, focus loss, change in selected item or relevant tree mutation
/// must mint a new snapshot. Retain the previous object only if the context is unchanged.
#[derive(Clone)]
pub struct Snapshot {
    scene: Scene,
    effects: Vec<(u32, Effect)>,
}

impl Snapshot {
    pub fn new(scope: Scope, selected: Option<u32>, controls: &[Control]) -> Result<Self, Error> {
        if selected == Some(0) || controls.len() > crate::MAX_ROWS {
            return Err(Error::InvalidScene);
        }
        let mut nodes = vec![];
        let mut effects = vec![];
        for c in controls {
            let (id, node, in_scope) = match c.effect {
                Effect::OpenReply { item, control } => {
                    if item == 0 {
                        return Err(Error::InvalidScene);
                    }
                    (
                        control,
                        Node::new(control, Role::Button, "Reply"),
                        Some(item) == selected,
                    )
                }
                Effect::FocusEditor { control } => (
                    control,
                    Node::new(control, Role::Field, "Message composer").alias("write this"),
                    true,
                ),
            };
            if in_scope && c.visible && c.enabled {
                nodes.push(node);
                effects.push((id, c.effect));
            } else {
                nodes.push(node.hidden_or_disabled());
            }
        }
        Ok(Self {
            scene: Scene::new(scope, nodes)?,
            effects,
        })
    }
}

pub enum Proposal {
    Preview(Effect, Ticket),
    Ambiguous,
    Abstain,
    Unsupported,
}

/// Explicit activation is scoped to one snapshot. There is no send/submit, value setter,
/// general click operation, external navigation or method for choosing an ambiguous row.
pub struct OptedInWindow {
    session: Session,
    granted: Snapshot,
    active: bool,
}

impl OptedInWindow {
    pub fn allow_fixture(window: &Snapshot) -> Self {
        Self {
            session: Session::new(window.scene.clone()),
            granted: window.clone(),
            active: true,
        }
    }
    pub fn revoke(&mut self) {
        self.session.cancel();
        self.active = false;
    }
    fn check(&mut self, window: &Snapshot) -> Result<(), Error> {
        if !self.active {
            return Err(Error::Expired);
        }
        if !self.granted.scene.same_snapshot(&window.scene) {
            self.revoke();
            return Err(Error::SceneChanged);
        }
        Ok(())
    }
    fn effect(&self, id: u32) -> Option<Effect> {
        self.granted
            .effects
            .iter()
            .find(|(n, _)| *n == id)
            .map(|(_, e)| *e)
    }
    pub fn preview(&mut self, window: &Snapshot, phrase: &str) -> Result<Proposal, Error> {
        self.check(window)?;
        let t = self.session.begin();
        if !phrase.eq_ignore_ascii_case("reply") && !phrase.eq_ignore_ascii_case("write this") {
            return Ok(Proposal::Unsupported);
        }
        self.session.update(&t, 1, Stage::Final, phrase)?;
        let v = self.session.view();
        match v.decision() {
            Decision::Confirm => {
                let effect = self.effect(v.hits()[0].id).ok_or(Error::SceneChanged)?;
                Ok(Proposal::Preview(
                    effect,
                    v.ticket().ok_or(Error::Expired)?.clone(),
                ))
            }
            Decision::Choose => Ok(Proposal::Ambiguous),
            _ => Ok(Proposal::Abstain),
        }
    }
    pub fn cancel(&mut self) {
        self.session.cancel();
    }
    pub fn confirm(&mut self, window: &Snapshot, ticket: &Ticket) -> Result<Effect, Error> {
        self.check(window)?;
        let row = self.session.confirm(ticket, &window.scene)?;
        self.effect(row.id).ok_or(Error::SceneChanged)
    }
    pub fn current(&self) -> Option<Effect> {
        if !self.active {
            return None;
        }
        self.session.selected().and_then(|hit| self.effect(hit.id))
    }
    pub fn undo(&mut self, window: &Snapshot) -> Result<bool, Error> {
        self.check(window)?;
        Ok(self.session.undo())
    }
}
