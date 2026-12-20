use batto::ingress::{Frame, HudState, Ingress, FINAL_TICKS, LEVELS, SILENCE_TICKS};
use batto::{demo_scene, Clarification, Error, Turn};

fn speaking(s: &mut Ingress) -> Turn {
    let t = s.start();
    s.frame(&t, Frame::tone(42)).unwrap();
    s.frame(&t, Frame::tone(64)).unwrap();
    t
}

#[test]
fn hud_explains_manual_choice_until_a_fresh_selection() {
    let mut s = Ingress::new(demo_scene());
    let t = speaking(&mut s);
    s.release(&t).unwrap();
    s.final_text(&t, 1, "settings or profile").unwrap();
    let old = s.hud().epoch;
    assert_eq!(s.hud().clarification, Some(Clarification::Alternatives));
    assert!(!s.hud().can_confirm);
    assert_eq!(s.confirm(old), Err(Error::Expired));
    s.choose(old, 2).unwrap();
    assert_eq!(s.hud().clarification, None);
    assert!(s.hud().can_confirm);
    assert_eq!(s.confirm(old), Err(Error::Expired));
    s.confirm(s.hud().epoch).unwrap();
    assert_eq!(s.hud().selected.unwrap().label, "Profile");
}

#[test]
fn gesture_silence_and_model_can_never_select() {
    let mut host = Ingress::new(demo_scene());
    assert_eq!(host.hud().state, HudState::Idle);
    let turn = speaking(&mut host);
    let h = host.hud();
    assert_eq!(h.state, HudState::Listening);
    assert_eq!(h.source, "generated-fixture");
    assert!(!h.mic_active);
    assert!(h.armed);
    assert!(h.level > 0 && h.level <= 100);
    assert_eq!(h.levels.len(), LEVELS);
    host.partial(&turn, 1, "open set").unwrap();
    assert_eq!(host.hud().state, HudState::Preview);
    assert_eq!(host.hud().candidates[0].label, "Settings");
    assert!(!host.hud().can_confirm);
    let previous = host.hud().epoch;
    for _ in 0..SILENCE_TICKS {
        host.frame(&turn, Frame::silence()).unwrap();
    }
    assert!(!host.hud().armed);
    assert!(host.hud().selected.is_none());
    assert_eq!(host.confirm(previous), Err(Error::Expired));
    host.final_text(&turn, 2, "open settings actually profile")
        .unwrap();
    assert!(host.hud().can_confirm);
    assert_eq!(host.confirm(previous), Err(Error::Expired));
    let current = host.hud().epoch;
    host.confirm(current).unwrap();
    assert_eq!(host.hud().selected.unwrap().label, "Profile");
    assert_eq!(host.hud().state, HudState::Confirmed);
    assert_eq!(host.confirm(current), Err(Error::Expired));
}

#[test]
fn release_does_not_promote_a_partial_or_accept_late_audio() {
    let mut s = Ingress::new(demo_scene());
    let t = speaking(&mut s);
    s.partial(&t, 1, "open settings").unwrap();
    s.release(&t).unwrap();
    assert_eq!(s.frame(&t, Frame::tone(90)), Err(Error::Expired));
    assert_eq!(s.partial(&t, 2, "profile"), Err(Error::Expired));
    for _ in 0..FINAL_TICKS {
        s.wait_tick(&t).unwrap();
    }
    assert_eq!(s.hud().state, HudState::Abstain);
    assert_eq!(s.final_text(&t, 2, "open settings"), Err(Error::Expired));
    assert!(!s.hud().can_confirm);
}

#[test]
fn inactive_noise_and_interrupted_turn_never_confirm() {
    let mut s = Ingress::new(demo_scene());
    let empty = s.start();
    s.frame(&empty, Frame::tone(100)).unwrap();
    s.frame(&empty, Frame::silence()).unwrap();
    assert_eq!(
        s.partial(&empty, 1, "open settings"),
        Err(Error::NotAvailable)
    );
    s.release(&empty).unwrap();
    assert_eq!(s.hud().state, HudState::Abstain);
    let t = speaking(&mut s);
    s.partial(&t, 1, "open reddit").unwrap();
    s.release(&t).unwrap();
    let replacement = speaking(&mut s);
    assert_eq!(s.final_text(&t, 2, "settings"), Err(Error::Expired));
    s.cancel();
    assert_eq!(s.hud().state, HudState::Cancelled);
    assert_eq!(s.release(&replacement), Err(Error::Expired));
    assert_eq!(s.hud().levels, [0; LEVELS]);
    assert!(!s.hud().armed && !s.hud().mic_active);
}

#[test]
fn premature_and_duplicate_finals_are_rejected_but_the_current_turn_survives() {
    let mut s = Ingress::new(demo_scene());
    let t = speaking(&mut s);
    assert_eq!(s.final_text(&t, 1, "settings"), Err(Error::Expired));
    s.partial(&t, 1, "open reddit").unwrap();
    s.release(&t).unwrap();
    assert_eq!(s.final_text(&t, 1, "settings"), Err(Error::Expired));
    s.final_text(&t, 2, "open reddit").unwrap();
    assert_eq!(s.final_text(&t, 3, "settings"), Err(Error::Expired));
    assert!(!s.hud().can_confirm);
    s.choose(s.hud().epoch, 2).unwrap();
    let old = s.hud().epoch;
    s.replace_scene(demo_scene());
    assert_eq!(s.confirm(old), Err(Error::Expired));
    assert!(s.hud().selected.is_none());
}

#[test]
fn rejected_final_input_never_leaves_a_live_preview() {
    let mut s = Ingress::new(demo_scene());
    let t = speaking(&mut s);
    s.partial(&t, 1, "profile").unwrap();
    s.release(&t).unwrap();
    assert_eq!(s.final_text(&t, 2, "bad\0input"), Err(Error::InvalidInput));
    assert_eq!(s.hud().state, HudState::Error);
    assert!(s.hud().candidates.is_empty());
    assert!(!s.hud().can_confirm);
    let t = speaking(&mut s);
    s.release(&t).unwrap();
    s.final_text(&t, 1, "checkout").unwrap();
    assert_eq!(s.hud().state, HudState::Abstain);
}
