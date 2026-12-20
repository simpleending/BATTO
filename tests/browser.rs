use batto::{
    browser::{Control, Effect, OptedInWindow, Proposal, Snapshot},
    fixture::DEMO_SCOPE,
    Error, Ticket,
};

fn fixture(selected: Option<u32>) -> Snapshot {
    Snapshot::new(
        DEMO_SCOPE,
        selected,
        &[
            Control::reply(11, 101),
            Control::reply(22, 102),
            Control::editor(103),
        ],
    )
    .unwrap()
}
fn preview(gate: &mut OptedInWindow, scene: &Snapshot, q: &str, expected: Effect) -> Ticket {
    let Proposal::Preview(effect, t) = gate.preview(scene, q).unwrap() else {
        panic!("expected a scoped preview")
    };
    assert_eq!(effect, expected);
    t
}
#[test]
fn reply_targets_the_selected_item_not_the_first_identical_button() {
    let scope = fixture(Some(22));
    let mut gate = OptedInWindow::allow_fixture(&scope);
    let expected = Effect::OpenReply {
        item: 22,
        control: 102,
    };
    let t = preview(&mut gate, &scope, "Reply", expected);
    assert_eq!(gate.current(), None);
    assert_eq!(gate.confirm(&scope, &t), Ok(expected));
    assert_eq!(gate.confirm(&scope, &t), Err(Error::Expired));
    assert_eq!(gate.current(), Some(expected));
    assert_eq!(gate.undo(&scope), Ok(true));
    assert_eq!(gate.current(), None);
}
#[test]
fn write_this_can_only_select_a_unique_visible_enabled_editor() {
    let mut disabled = Control::editor(104);
    disabled.enabled = false;
    let mut hidden = Control::editor(105);
    hidden.visible = false;
    let scope = Snapshot::new(DEMO_SCOPE, None, &[disabled, hidden, Control::editor(103)]).unwrap();
    let mut gate = OptedInWindow::allow_fixture(&scope);
    let expected = Effect::FocusEditor { control: 103 };
    let t = preview(&mut gate, &scope, "write this", expected);
    assert_eq!(gate.current(), None);
    assert_eq!(gate.confirm(&scope, &t), Ok(expected));
    let scope = Snapshot::new(DEMO_SCOPE, None, &[disabled, hidden]).unwrap();
    let mut gate = OptedInWindow::allow_fixture(&scope);
    assert!(matches!(
        gate.preview(&scope, "Write This"),
        Ok(Proposal::Abstain)
    ));
}
#[test]
fn unrelated_or_unselected_items_never_substitute_for_selection() {
    for selected in [None, Some(33)] {
        let scope = fixture(selected);
        let mut gate = OptedInWindow::allow_fixture(&scope);
        assert!(matches!(
            gate.preview(&scope, "reply"),
            Ok(Proposal::Abstain)
        ));
        assert!(gate.current().is_none());
    }
}
#[test]
fn ambiguous_editors_and_duplicate_reply_options_offer_no_action() {
    let scope = Snapshot::new(
        DEMO_SCOPE,
        Some(22),
        &[
            Control::editor(103),
            Control::editor(104),
            Control::reply(22, 102),
            Control::reply(22, 105),
        ],
    )
    .unwrap();
    let mut gate = OptedInWindow::allow_fixture(&scope);
    for q in ["write this", "reply"] {
        assert!(matches!(gate.preview(&scope, q), Ok(Proposal::Ambiguous)));
        assert!(gate.current().is_none());
    }
}
#[test]
fn only_two_exact_requests_supported_and_new_input_retires_old_ticket() {
    let scope = fixture(Some(11));
    let mut gate = OptedInWindow::allow_fixture(&scope);
    for q in [
        "reply all",
        "write this: hello",
        "send",
        "reply and send",
        "confirm",
        "no reply",
        "click",
        "type",
        "reply\n",
    ] {
        let t = preview(
            &mut gate,
            &scope,
            "reply",
            Effect::OpenReply {
                item: 11,
                control: 101,
            },
        );
        assert!(matches!(gate.preview(&scope, q), Ok(Proposal::Unsupported)));
        assert_eq!(gate.confirm(&scope, &t), Err(Error::Expired));
        assert!(gate.current().is_none());
    }
}
#[test]
fn different_window_or_document_even_if_identical_burns_activation() {
    let scope = fixture(Some(22));
    for live in [fixture(Some(11)), fixture(Some(22)), fixture(None)] {
        let mut gate = OptedInWindow::allow_fixture(&scope);
        let t = preview(
            &mut gate,
            &scope,
            "reply",
            Effect::OpenReply {
                item: 22,
                control: 102,
            },
        );
        assert_eq!(gate.confirm(&live, &t), Err(Error::SceneChanged));
        assert_eq!(gate.confirm(&scope, &t), Err(Error::Expired));
        assert!(matches!(gate.preview(&scope, "reply"), Err(Error::Expired)));
        assert!(gate.current().is_none());
    }
}
#[test]
fn cancel_revoke_and_foreign_ticket_all_fail_closed() {
    let scope = fixture(Some(22));
    let mut a = OptedInWindow::allow_fixture(&scope);
    let mut b = OptedInWindow::allow_fixture(&scope);
    let t = preview(
        &mut a,
        &scope,
        "write this",
        Effect::FocusEditor { control: 103 },
    );
    let foreign = preview(
        &mut b,
        &scope,
        "write this",
        Effect::FocusEditor { control: 103 },
    );
    assert_eq!(a.confirm(&scope, &foreign), Err(Error::Expired));
    a.cancel();
    assert_eq!(a.confirm(&scope, &t), Err(Error::Expired));
    b.revoke();
    assert_eq!(b.confirm(&scope, &foreign), Err(Error::Expired));
    assert_eq!(b.undo(&scope), Err(Error::Expired));
}
#[test]
fn malformed_input_including_duplicate_id_on_unrelated_item_invalidates_snapshot() {
    for graph in [
        [Control::reply(11, 102), Control::reply(22, 102)],
        [Control::reply(11, 0), Control::editor(103)],
        [Control::reply(0, 101), Control::editor(103)],
    ] {
        assert!(matches!(
            Snapshot::new(DEMO_SCOPE, Some(22), &graph),
            Err(Error::InvalidScene)
        ));
    }
}
