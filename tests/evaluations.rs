//! Deterministic fixture-only evaluations. Each path sees 1,024 different
//! snapshots and identities. No real windows, devices, model or user profiles.
use batto::{
    browser::{Control, Effect, OptedInWindow, Proposal, Snapshot},
    ingress::{Frame, HudState, Ingress, FINAL_TICKS, SILENCE_TICKS},
    Clarification, Decision, Error, Node, Role, Scene, Scope, Session, Stage,
};
use std::time::Duration;

const CASES: u32 = 1024;

fn scope(id: u32) -> Scope {
    Scope {
        surface: 1 + u64::from(id % 8),
        document: 1 + u64::from(id / 8 % 16),
        revision: 1 + u64::from(id / 128),
    }
}

fn records(id: u32) -> (Scene, String, String) {
    let left = format!("Orchid {id}");
    let right = format!("Harbor {id}");
    let mut nodes = vec![
        Node::new(id, Role::Button, &left),
        Node::new(id + CASES, Role::Tab, &right),
        Node::new(id + CASES * 2, Role::Button, &left).hidden_or_disabled(),
    ];
    if id % 2 == 0 {
        nodes.reverse();
    }
    let scene = Scene::new(scope(id), nodes).unwrap();
    assert_eq!(scene.scope(), scope(id));
    (scene, left, right)
}

#[test]
fn transcript_correction_requires_current_snapshot_and_fresh_confirmation() {
    for id in 1..=CASES {
        let (scene, left, right) = records(id);
        let mut host = Session::new(scene.clone());
        let turn = host.begin();
        let seq = u64::from(id);
        host.update(&turn, seq, Stage::Partial, &left).unwrap();
        assert_eq!(host.view().decision(), Decision::Preview);
        assert!(host.view().ticket().is_none());
        host.update(
            &turn,
            seq + 1,
            Stage::Final,
            &format!("{left} actually {right}"),
        )
        .unwrap();
        let ticket = host.view().ticket().unwrap().clone();
        assert_eq!(ticket.serial(), host.view().epoch());
        assert_eq!(host.view().hits()[0].label, right);
        assert!(host.selected().is_none());
        assert_eq!(host.confirm(&ticket, &scene).unwrap().id, id + CASES);
        assert_eq!(host.confirm(&ticket, &scene), Err(Error::Expired));
        assert_eq!(host.selected().unwrap().label, right);
        assert!(host.undo());
        assert!(host.selected().is_none());
        assert!(!host.undo());

        let t = host.begin();
        host.update(&t, 1, Stage::Final, &left).unwrap();
        let stale = host.view().ticket().unwrap().clone();
        let changed = records(id).0; // Equal labels, ids and scope do not extend the old grant.
        assert_eq!(host.confirm(&stale, &changed), Err(Error::SceneChanged));
        host.replace_scene(changed);
        assert_eq!(
            host.update(&t, 2, Stage::Final, &right),
            Err(Error::Expired)
        );
        assert!(host.selected().is_none());
    }
}

#[test]
fn browser_reply_editor_and_decoys_recheck_selection_and_consent() {
    for id in 1..=CASES {
        let reply = Control::reply(id, id + CASES);
        let field = Control::editor(id + 2 * CASES);
        let decoy = Control::reply(id + 1, id + 3 * CASES);
        let mut hidden = Control::editor(id + 4 * CASES);
        hidden.visible = id % 2 == 0;
        hidden.enabled = !hidden.visible;
        let mut controls = [decoy, reply, field, hidden];
        controls.rotate_left((id % 4) as usize);
        let snapshot = Snapshot::new(scope(id), Some(id), &controls).unwrap();
        let mut window = OptedInWindow::allow_fixture(&snapshot);
        let cases = [
            (
                "reply",
                Effect::OpenReply {
                    item: id,
                    control: id + CASES,
                },
            ),
            (
                "write this",
                Effect::FocusEditor {
                    control: id + 2 * CASES,
                },
            ),
        ];
        for (words, expected) in cases {
            let Proposal::Preview(effect, ticket) = window.preview(&snapshot, words).unwrap()
            else {
                panic!("missing {words} in scene {id}");
            };
            assert_eq!(effect, expected);
            assert_eq!(window.current(), None);
            assert_eq!(window.confirm(&snapshot, &ticket), Ok(expected));
            assert_eq!(window.current(), Some(expected));
            assert_eq!(window.confirm(&snapshot, &ticket), Err(Error::Expired));
            assert_eq!(window.undo(&snapshot), Ok(true));
            assert_eq!(window.current(), None);
        }
        let Proposal::Preview(_, old) = window.preview(&snapshot, "Reply").unwrap() else {
            panic!("no preview for {id}");
        };
        window.cancel();
        assert_eq!(window.confirm(&snapshot, &old), Err(Error::Expired));
        assert!(matches!(
            window.preview(&snapshot, "reply and send"),
            Ok(Proposal::Unsupported)
        ));
        let changed = Snapshot::new(scope(id), None, &controls).unwrap();
        assert!(matches!(
            window.preview(&changed, "Reply"),
            Err(Error::SceneChanged)
        ));
        let mut next = OptedInWindow::allow_fixture(&changed);
        assert!(matches!(
            next.preview(&changed, "Reply"),
            Ok(Proposal::Abstain)
        ));
        next.revoke();
        assert!(matches!(
            next.preview(&changed, "write this"),
            Err(Error::Expired)
        ));
    }
}

#[test]
fn voiced_turn_waits_for_final_then_explicit_choice_and_confirmation() {
    for id in 1..=CASES {
        let (scene, left, right) = records(id);
        let mut host = Ingress::new(scene.clone());
        let t = host.start();
        host.frame(&t, Frame::tone((id % 8) as u8)).unwrap();
        assert_eq!(host.partial(&t, 1, &left), Err(Error::NotAvailable));
        for _ in 0..2 {
            host.frame(&t, Frame::tone(8 + (id % 93) as u8)).unwrap();
        }
        host.partial(&t, 1, &left).unwrap();
        assert!(!host.hud().can_confirm);
        if id % 2 == 0 {
            for _ in 0..SILENCE_TICKS {
                host.frame(&t, Frame::silence()).unwrap();
            }
        } else {
            host.release(&t).unwrap();
        }
        for _ in 0..(id as usize % FINAL_TICKS) {
            host.wait_tick(&t).unwrap();
        }
        host.final_text(&t, 2, &format!("{left} or {right}"))
            .unwrap();
        assert_eq!(host.hud().clarification, Some(Clarification::Alternatives));
        let epoch = host.hud().epoch;
        assert_eq!(host.confirm(epoch), Err(Error::Expired));
        let slot = 1 + (id % 2) as usize;
        let expected = host.hud().candidates[slot - 1].id;
        assert!(expected == id || expected == id + CASES);
        host.choose(epoch, slot).unwrap();
        assert_eq!(host.confirm(epoch), Err(Error::Expired));
        host.confirm(host.hud().epoch).unwrap();
        assert_eq!(host.hud().selected.unwrap().id, expected);
        assert_eq!(host.hud().state, HudState::Confirmed);
        let expired = host.start();
        host.cancel();
        assert_eq!(host.final_text(&expired, 1, &left), Err(Error::Expired));
        host.replace_scene(scene);
        assert!(host.hud().selected.is_none());
    }
}

#[test]
fn model_hints_are_bounded_one_shot_and_cannot_become_tickets() {
    for id in 1..=CASES {
        let title = format!("Collection {id}");
        let scene = Scene::new(
            scope(id),
            vec![
                Node::new(id, Role::Link, &format!("{title} East")),
                Node::new(id + CASES, Role::Link, &format!("{title} West")),
            ],
        )
        .unwrap();
        let mut host = Session::new(scene);
        let turn = host.begin();
        host.update(&turn, 1, Stage::Final, &title).unwrap();
        assert_eq!(host.view().decision(), Decision::Choose);
        let request = host.model_request(Duration::from_secs(5)).unwrap();
        assert_eq!(request.epoch(), host.view().epoch());
        assert!(!request.cancelled());
        assert!(request.llama_request().contains(&title.to_lowercase()));
        let (reply, expected) = match id % 5 {
            0 => (r#"{"pick":0}"#, Ok(None)),
            1 => (r#"{"pick":1}"#, Ok(Some(1))),
            2 => (r#"{"pick":2}"#, Ok(Some(2))),
            3 => (r#"{"pick":3}"#, Err(Error::InvalidReply)),
            _ => (r#"{"pick":1,"send":true}"#, Err(Error::InvalidReply)),
        };
        assert_eq!(host.accept(&request, reply), expected);
        assert!(request.cancelled());
        assert_eq!(host.accept(&request, reply), Err(Error::Expired));
        assert_eq!(host.view().hint(), expected.unwrap_or(None));
        assert!(host.view().ticket().is_none());
        assert!(host.selected().is_none());
    }
}
