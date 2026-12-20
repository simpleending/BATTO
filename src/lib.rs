//! BATTO: typed transcript updates, constrained suggestions and a fixture-only selection.
pub mod browser;
pub mod fixture;
mod index;
pub mod ingress;
mod model;

pub use fixture::demo_scene;
pub use index::{Clarification, Hit, Node, Role, Scene, Scope, MAX_HITS, MAX_INPUT, MAX_ROWS};
pub use model::Request;
use std::{sync::Arc, time::Duration};

#[derive(Debug, Copy, Clone, Eq, PartialEq)]
pub enum Error {
    InvalidScene,
    InvalidInput,
    InvalidChoice,
    InvalidReply,
    Expired,
    SceneChanged,
    NotAvailable,
}

#[derive(Debug, Copy, Clone, Eq, PartialEq)]
pub enum Stage {
    Partial,
    Final,
}

#[derive(Debug, Copy, Clone, Eq, PartialEq)]
pub enum Decision {
    Idle,
    NoMatch,
    Blocked,
    Preview,
    Choose,
    Confirm,
}

#[derive(Clone, Debug)]
pub struct Turn(Arc<()>);

/// A display number is not authority: confirmation also checks the opaque allocation.
#[derive(Clone, Debug)]
pub struct Ticket {
    identity: Arc<()>,
    serial: u64,
}
impl Ticket {
    pub fn serial(&self) -> u64 {
        self.serial
    }
}

pub struct View {
    epoch: u64,
    hits: Vec<Hit>,
    decision: Decision,
    clarification: Option<Clarification>,
    hint: Option<usize>,
    ticket: Option<Ticket>,
}
impl View {
    fn blank(epoch: u64) -> Self {
        View {
            epoch,
            hits: vec![],
            decision: Decision::Idle,
            clarification: None,
            hint: None,
            ticket: None,
        }
    }
    pub fn decision(&self) -> Decision {
        self.decision
    }
    /// A reason to ask for an independent choice instead of consulting a model.
    pub fn clarification(&self) -> Option<Clarification> {
        self.clarification
    }
    pub fn hits(&self) -> &[Hit] {
        &self.hits
    }
    pub fn ticket(&self) -> Option<&Ticket> {
        self.ticket.as_ref()
    }
    pub fn epoch(&self) -> u64 {
        self.epoch
    }
    /// One-based row number. Only a suggestion, never a change of order or selection.
    pub fn hint(&self) -> Option<usize> {
        self.hint
    }
}

struct Progress {
    token: Turn,
    last_sequence: u64,
    sealed: bool,
}

pub struct Session {
    scene: Scene,
    progress: Option<Progress>,
    view: View,
    query: String,
    pending: Option<Request>,
    issued: bool,
    selected: Option<Hit>,
    undo: Vec<Option<Hit>>,
}

impl Drop for Session {
    fn drop(&mut self) {
        self.revoke_request();
    }
}

impl Session {
    pub fn new(scene: Scene) -> Self {
        Self {
            scene,
            progress: None,
            view: View::blank(0),
            query: String::new(),
            pending: None,
            issued: false,
            selected: None,
            undo: Vec::new(),
        }
    }
    pub fn view(&self) -> &View {
        &self.view
    }
    pub fn selected(&self) -> Option<&Hit> {
        self.selected.as_ref()
    }
    fn revoke_request(&mut self) {
        if let Some(req) = self.pending.take() {
            req.cancel();
        }
    }
    fn clear_view(&mut self) {
        self.revoke_request();
        self.issued = false;
        self.query.clear();
        self.view = View::blank(
            self.view
                .epoch
                .checked_add(1)
                .expect("generation exhausted"),
        );
    }
    pub fn cancel(&mut self) {
        self.clear_view();
        self.progress = None;
    }
    pub fn replace_scene(&mut self, scene: Scene) {
        self.cancel();
        self.scene = scene;
        self.selected = None;
        self.undo.clear();
    }
    pub fn begin(&mut self) -> Turn {
        self.cancel();
        let token = Turn(Arc::new(()));
        self.progress = Some(Progress {
            token: token.clone(),
            last_sequence: 0,
            sealed: false,
        });
        token
    }

    /// Each event replaces the *entire* latest hypothesis, never appends to it.
    pub fn update(&mut self, turn: &Turn, seq: u64, stage: Stage, raw: &str) -> Result<(), Error> {
        let p = self.progress.as_mut().ok_or(Error::Expired)?;
        if !Arc::ptr_eq(&p.token.0, &turn.0) || p.sealed || seq <= p.last_sequence {
            return Err(Error::Expired);
        }
        p.last_sequence = seq;
        p.sealed = stage == Stage::Final;
        self.clear_view();
        let ranking = self.scene.query(raw)?;
        self.query = ranking.phrase;
        self.view.hits = ranking.hits;
        self.view.decision = if ranking.blocked {
            Decision::Blocked
        } else if self.view.hits.is_empty() {
            Decision::NoMatch
        } else if !ranking.exact && (stage == Stage::Final || self.view.hits.len() > 1) {
            self.view.clarification = ranking.clarification;
            Decision::Choose
        } else {
            Decision::Preview
        };
        if stage == Stage::Final && ranking.exact {
            self.prepare();
        }
        Ok(())
    }

    fn prepare(&mut self) {
        self.view.ticket = Some(Ticket {
            identity: Arc::new(()),
            serial: self.view.epoch,
        });
        self.view.decision = Decision::Confirm;
    }

    /// A user may resolve ambiguity only after the final transcript.
    pub fn choose(&mut self, epoch: u64, slot: usize) -> Result<(), Error> {
        if self.view.epoch != epoch || !self.progress.as_ref().is_some_and(|p| p.sealed) {
            return Err(Error::Expired);
        }
        if self.view.decision != Decision::Choose || slot == 0 || slot > self.view.hits.len() {
            return Err(Error::InvalidChoice);
        }
        let hit = self.view.hits[slot - 1].clone();
        self.clear_view();
        self.view.hits.push(hit);
        self.prepare();
        Ok(())
    }

    /// Only side effect: select one row on this in-memory fixture.
    pub fn confirm(&mut self, ticket: &Ticket, live: &Scene) -> Result<Hit, Error> {
        let current = self.view.ticket().ok_or(Error::Expired)?;
        if !Arc::ptr_eq(&current.identity, &ticket.identity) {
            return Err(Error::Expired);
        }
        let hit = self.view.hits[0].clone();
        self.cancel();
        if !self.scene.verifies(live, &hit) {
            self.replace_scene(live.clone());
            return Err(Error::SceneChanged);
        }
        if self.undo.len() == 32 {
            self.undo.remove(0);
        }
        self.undo.push(self.selected.replace(hit.clone()));
        Ok(hit)
    }

    pub fn undo(&mut self) -> bool {
        self.cancel();
        match self.undo.pop() {
            Some(prior) => {
                self.selected = prior;
                true
            }
            None => false,
        }
    }

    /// Request identity and deadline are attached by the host, not the model.
    pub fn model_request(&mut self, budget: Duration) -> Result<Request, Error> {
        if self.issued
            || self.view.decision != Decision::Choose
            || self.view.clarification.is_some()
            || self.view.hits.len() < 2
        {
            return Err(Error::NotAvailable);
        }
        let request = Request::new(&self.query, self.view.hits(), self.view.epoch, budget)?;
        self.pending = Some(request.clone());
        self.issued = true;
        Ok(request)
    }

    pub fn accept(&mut self, req: &Request, reply: &str) -> Result<Option<usize>, Error> {
        let current = self.pending.as_ref().ok_or(Error::Expired)?;
        if !current.same_job(req) || req.epoch() != self.view.epoch {
            return Err(Error::Expired);
        }
        let result = req.decode(reply);
        self.revoke_request();
        let hint = result?;
        self.view.hint = hint;
        Ok(hint)
    }
}
