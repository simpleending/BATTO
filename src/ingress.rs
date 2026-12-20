//! Generated signal + independent scripted transcript ingress.
//! No device access and no claim the waveform is recognized as speech.
use crate::{Clarification, Decision, Error, Hit, Scene, Session, Stage, Turn};
use std::sync::Arc;

pub const LEVELS: usize = 24;
pub const SAMPLE_RATE: usize = 16_000;
pub const FRAME_SAMPLES: usize = 512;
pub const FRAME_MS: usize = FRAME_SAMPLES * 1000 / SAMPLE_RATE;
pub const SILENCE_TICKS: usize = 7;
pub const FINAL_TICKS: usize = 32;
const MAX_FRAMES: usize = 12_000 / FRAME_MS;

/// Only synthetic PCM is constructed here; no host audio stream is opened.
pub struct Frame([i16; FRAME_SAMPLES]);
impl Frame {
    pub fn silence() -> Self {
        Self([0; FRAME_SAMPLES])
    }
    /// Deterministic 250 Hz square tone; samples are not retained between meter updates.
    pub fn tone(percent: u8) -> Self {
        let strength = (i32::from(percent.min(100)) * i32::from(i16::MAX) / 100) as i16;
        Self(std::array::from_fn(|i| {
            if i % 64 < 32 {
                strength
            } else {
                -strength
            }
        }))
    }
    fn rms_percent(&self) -> u8 {
        let sum: u64 = self.0.iter().map(|&x| i64::from(x).pow(2) as u64).sum();
        ((sum as f64 / FRAME_SAMPLES as f64).sqrt() * 100. / f64::from(i16::MAX))
            .round()
            .min(100.) as u8
    }
}

#[derive(Debug, Copy, Clone, PartialEq, Eq)]
pub enum HudState {
    Idle,
    Listening,
    Preview,
    Confirmed,
    Cancelled,
    Abstain,
    Error,
}

/// Presentation-only data: no ticket, pending work handle or confirmation authority.
pub struct Hud<'a> {
    pub state: HudState,
    pub source: &'static str,
    pub mic_active: bool,
    pub armed: bool,
    pub level: u8,
    pub levels: [u8; LEVELS],
    pub candidates: &'a [Hit],
    pub clarification: Option<Clarification>,
    pub epoch: u64,
    pub can_confirm: bool,
    pub selected: Option<&'a Hit>,
}

#[derive(Debug, Copy, Clone, PartialEq, Eq)]
enum Phase {
    Idle,
    Armed,
    Streaming,
    Waiting,
    Final,
    Done,
}

pub struct Ingress {
    live: Scene,
    session: Session,
    token: Option<Turn>,
    phase: Phase,
    state: HudState,
    levels: [u8; LEVELS],
    frames: usize,
    streak: usize,
    wait: usize,
}

impl Ingress {
    pub fn new(scene: Scene) -> Self {
        Self {
            live: scene.clone(),
            session: Session::new(scene),
            token: None,
            phase: Phase::Idle,
            state: HudState::Idle,
            levels: [0; LEVELS],
            frames: 0,
            streak: 0,
            wait: 0,
        }
    }
    pub fn hud(&self) -> Hud<'_> {
        let view = self.session.view();
        let armed = matches!(self.phase, Phase::Armed | Phase::Streaming);
        Hud {
            state: self.state,
            source: "generated-fixture",
            mic_active: false,
            armed,
            level: if armed { self.levels[LEVELS - 1] } else { 0 },
            levels: self.levels,
            candidates: view.hits(),
            clarification: view.clarification(),
            epoch: view.epoch(),
            can_confirm: self.phase == Phase::Final && view.ticket().is_some(),
            selected: self.session.selected(),
        }
    }
    pub fn start(&mut self) -> Turn {
        let turn = self.session.begin();
        self.token = Some(turn.clone());
        self.frames = 0;
        self.wait = 0;
        self.streak = 0;
        self.levels.fill(0);
        self.phase = Phase::Armed;
        self.state = HudState::Listening;
        turn
    }
    fn check(&self, turn: &Turn) -> Result<(), Error> {
        if self
            .token
            .as_ref()
            .is_some_and(|t| Arc::ptr_eq(&turn.0, &t.0))
        {
            Ok(())
        } else {
            Err(Error::Expired)
        }
    }
    fn abandon(&mut self, state: HudState) {
        self.session.cancel();
        self.phase = Phase::Done;
        self.state = state;
        self.token = None;
        self.levels.fill(0);
    }
    pub fn cancel(&mut self) {
        self.abandon(HudState::Cancelled);
    }
    pub fn replace_scene(&mut self, new: Scene) {
        self.cancel();
        self.live = new.clone();
        self.session.replace_scene(new);
    }

    /// Synthetic level gate, deliberately not production VAD. A single spike is insufficient.
    pub fn frame(&mut self, turn: &Turn, pcm: Frame) -> Result<(), Error> {
        self.check(turn)?;
        if !matches!(self.phase, Phase::Armed | Phase::Streaming) {
            return Err(Error::Expired);
        }
        let level = pcm.rms_percent();
        self.levels.rotate_left(1);
        self.levels[LEVELS - 1] = level;
        self.frames += 1;
        if self.frames >= MAX_FRAMES {
            self.abandon(HudState::Abstain);
        } else if self.phase == Phase::Armed {
            self.streak = if level >= 8 { self.streak + 1 } else { 0 };
            if self.streak >= 2 {
                self.phase = Phase::Streaming;
                self.streak = 0;
            }
        } else {
            self.streak = if level < 4 { self.streak + 1 } else { 0 };
            if self.streak >= SILENCE_TICKS {
                self.release(turn)?;
            }
        }
        Ok(())
    }

    pub fn partial(&mut self, turn: &Turn, seq: u64, text: &str) -> Result<(), Error> {
        self.check(turn)?;
        match self.phase {
            Phase::Armed => return Err(Error::NotAvailable),
            Phase::Streaming => (),
            _ => return Err(Error::Expired),
        }
        self.transcript(turn, seq, Stage::Partial, text)
    }

    /// End of input is only permission to await an authoritative final transcript.
    pub fn release(&mut self, turn: &Turn) -> Result<(), Error> {
        self.check(turn)?;
        match self.phase {
            Phase::Armed => self.abandon(HudState::Abstain),
            Phase::Streaming => self.phase = Phase::Waiting,
            _ => return Err(Error::Expired),
        }
        Ok(())
    }
    /// Advance one virtual fixture clock step while waiting on an independent transcript producer.
    pub fn wait_tick(&mut self, turn: &Turn) -> Result<(), Error> {
        self.check(turn)?;
        if self.phase != Phase::Waiting {
            return Err(Error::Expired);
        }
        self.wait += 1;
        if self.wait >= FINAL_TICKS {
            self.abandon(HudState::Abstain);
        }
        Ok(())
    }
    pub fn final_text(&mut self, turn: &Turn, seq: u64, text: &str) -> Result<(), Error> {
        self.check(turn)?;
        if self.phase != Phase::Waiting {
            return Err(Error::Expired);
        }
        self.transcript(turn, seq, Stage::Final, text)?;
        self.token = None;
        self.phase = Phase::Final;
        self.levels.fill(0);
        Ok(())
    }
    fn transcript(&mut self, turn: &Turn, seq: u64, stage: Stage, text: &str) -> Result<(), Error> {
        if let Err(e) = self.session.update(turn, seq, stage, text) {
            if e != Error::Expired {
                self.abandon(HudState::Error);
            }
            return Err(e);
        }
        self.state = match self.session.view().decision() {
            Decision::Preview | Decision::Confirm | Decision::Choose => HudState::Preview,
            _ if stage == Stage::Partial => HudState::Listening,
            _ => HudState::Abstain,
        };
        Ok(())
    }
    pub fn choose(&mut self, epoch: u64, slot: usize) -> Result<(), Error> {
        if self.phase != Phase::Final {
            return Err(Error::Expired);
        }
        self.session.choose(epoch, slot)
    }
    /// Trusted fixture UI channel only. Neither model responses nor transcripts call this.
    pub fn confirm(&mut self, epoch: u64) -> Result<(), Error> {
        if self.phase != Phase::Final || self.session.view().epoch() != epoch {
            return Err(Error::Expired);
        }
        let ticket = self.session.view().ticket().ok_or(Error::Expired)?.clone();
        self.session.confirm(&ticket, &self.live)?;
        self.phase = Phase::Done;
        self.state = HudState::Confirmed;
        Ok(())
    }
}
