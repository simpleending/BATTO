use batto::{demo_scene, Clarification, Decision, Error, Node, Role, Scene, Scope, Session, Stage};
use std::time::Duration;

fn setup() -> (Session, Scene) {
    let scene = demo_scene();
    (Session::new(scene.clone()), scene)
}

fn finish(s: &mut Session, text: &str) {
    let turn = s.begin();
    s.update(&turn, 1, Stage::Final, text).unwrap();
}

#[test]
fn prefix_correction_then_single_commit_and_undo() {
    let (mut s, live) = setup();
    let turn = s.begin();
    s.update(&turn, 1, Stage::Partial, "open set").unwrap();
    assert_eq!(s.view().decision(), Decision::Preview);
    assert_eq!(s.view().hits()[0].label, "Settings");
    assert!(s.view().ticket().is_none());
    assert_eq!(s.selected(), None);
    s.update(&turn, 2, Stage::Final, "open settings no profile")
        .unwrap();
    let ticket = s.view().ticket().unwrap().clone();
    assert_eq!(s.selected(), None);
    assert_eq!(s.confirm(&ticket, &live).unwrap().label, "Profile");
    assert_eq!(s.selected().unwrap().label, "Profile");
    assert_eq!(s.confirm(&ticket, &live), Err(Error::Expired));
    assert!(s.undo());
    assert!(s.selected().is_none());
    assert!(!s.undo());
}

#[test]
fn disjunction_requires_choice_then_confirmation() {
    let (mut s, live) = setup();
    finish(&mut s, "open Reddit, the Gemini or the Antigravity Reddit");
    assert_eq!(s.view().decision(), Decision::Choose);
    assert_eq!(
        s.view()
            .hits()
            .iter()
            .map(|h| h.label.as_str())
            .collect::<Vec<_>>(),
        ["r/Gemini", "r/Antigravity"]
    );
    assert!(s.view().ticket().is_none());
    let epoch = s.view().epoch();
    assert_eq!(s.choose(epoch, 0), Err(Error::InvalidChoice));
    s.choose(epoch, 2).unwrap();
    let ticket = s.view().ticket().unwrap().clone();
    assert_eq!(s.choose(epoch, 1), Err(Error::Expired));
    assert_eq!(s.confirm(&ticket, &live).unwrap().label, "r/Antigravity");
}

#[test]
fn alternatives_cannot_request_advice_or_keep_an_earlier_hint() {
    let (mut s, _) = setup();
    let t = s.begin();
    s.update(&t, 1, Stage::Partial, "open reddit").unwrap();
    let early = s.model_request(Duration::from_secs(1)).unwrap();
    s.update(&t, 2, Stage::Final, "Gemini OR Antigravity")
        .unwrap();
    assert!(early.cancelled());
    assert_eq!(s.accept(&early, r#"{"pick":1}"#), Err(Error::Expired));
    for phrase in [
        "Gemini OR Antigravity",
        "open reddit or",
        "or open reddit",
        "profile or missing",
        "settings actually profile or help",
    ] {
        finish(&mut s, phrase);
        assert_eq!(s.view().decision(), Decision::Choose);
        assert_eq!(s.view().clarification(), Some(Clarification::Alternatives));
        assert!(matches!(
            s.model_request(Duration::from_secs(1)),
            Err(Error::NotAvailable)
        ));
        assert!(s.view().hint().is_none() && s.view().ticket().is_none());
    }
    finish(&mut s, "profile or settings actually reddit");
    assert_eq!(s.view().clarification(), None);
    assert!(s.model_request(Duration::from_secs(1)).is_ok());
}

#[test]
fn equivalent_visible_names_and_shared_exact_aliases_need_a_human() {
    for (left, right, query, reason) in [
        ("Inbox", "INBOX!", "in", Clarification::SameLabel),
        (
            "North team inbox",
            "South team inbox",
            "work inbox",
            Clarification::SharedAlias,
        ),
    ] {
        for (a, b) in [(left, right), (right, left)] {
            let scene = Scene::new(
                batto::fixture::DEMO_SCOPE,
                vec![
                    Node::new(11, Role::Tab, a).alias("work inbox"),
                    Node::new(22, Role::Tab, b).alias("work inbox"),
                ],
            )
            .unwrap();
            let mut s = Session::new(scene.clone());
            finish(&mut s, query);
            assert_eq!(s.view().clarification(), Some(reason));
            assert!(matches!(
                s.model_request(Duration::from_secs(1)),
                Err(Error::NotAvailable)
            ));
            assert!(s.view().ticket().is_none() && s.view().hint().is_none());
            s.choose(s.view().epoch(), 2).unwrap();
            assert_eq!(s.view().clarification(), None);
            let ticket = s.view().ticket().unwrap().clone();
            assert_eq!(s.confirm(&ticket, &scene).unwrap().id, 22);
        }
    }
}

#[test]
fn clarification_checks_the_winning_label_not_unrelated_collisions() {
    let scene = Scene::new(
        batto::fixture::DEMO_SCOPE,
        vec![
            Node::new(1, Role::Tab, "Maps").alias("library"),
            Node::new(2, Role::Tab, "Maps north").alias("library"),
            Node::new(3, Role::Tab, "Maps north"),
        ],
    )
    .unwrap();
    let mut s = Session::new(scene);
    finish(&mut s, "maps");
    assert_eq!(s.view().decision(), Decision::Confirm);
    assert_eq!(s.view().clarification(), None);
    finish(&mut s, "lib");
    // The visible Maps north row has an unmatched twin elsewhere in the scene.
    assert_eq!(s.view().clarification(), Some(Clarification::SameLabel));
    assert!(matches!(
        s.model_request(Duration::from_secs(1)),
        Err(Error::NotAvailable)
    ));
    let scene = Scene::new(
        batto::fixture::DEMO_SCOPE,
        vec![
            Node::new(1, Role::Tab, "North team").alias("shared inbox"),
            Node::new(2, Role::Tab, "North office").alias("shared inbox"),
        ],
    )
    .unwrap();
    s.replace_scene(scene);
    finish(&mut s, "north");
    assert_eq!(s.view().clarification(), None);
    assert!(s.model_request(Duration::from_secs(1)).is_ok());

    // Shared winning keys may be later in the list. Reordering the first
    // distinct row must not turn a collision into a model suggestion.
    let scene = Scene::new(
        batto::fixture::DEMO_SCOPE,
        vec![
            Node::new(1, Role::Tab, "Team dashboard"),
            Node::new(2, Role::Tab, "North office").alias("team inbox"),
            Node::new(3, Role::Tab, "South office").alias("team inbox"),
        ],
    )
    .unwrap();
    s.replace_scene(scene);
    finish(&mut s, "team");
    assert_eq!(s.view().clarification(), Some(Clarification::SharedAlias));
    assert!(s.model_request(Duration::from_secs(1)).is_err());
}

#[test]
fn duplicate_label_checks_cover_the_entire_permitted_snapshot() {
    let scope = batto::fixture::DEMO_SCOPE;
    let mut nodes: Vec<_> = (1..=4)
        .map(|i| Node::new(i, Role::Tab, &format!("Team {i}")))
        .collect();
    nodes.push(Node::new(5, Role::Tab, "Team archive"));
    nodes.push(Node::new(6, Role::Tab, "Team Archive!"));
    let mut s = Session::new(Scene::new(scope, nodes).unwrap());
    finish(&mut s, "team");
    assert_eq!(s.view().hits().len(), batto::MAX_HITS);
    assert_eq!(s.view().hits().last().unwrap().id, 5);
    assert_eq!(s.view().clarification(), Some(Clarification::SameLabel));
    assert!(s.model_request(Duration::from_secs(1)).is_err());

    let primary = Node::new(1, Role::Tab, "Inbox").alias("personal mail");
    let other = Node::new(2, Role::Tab, "INBOX!").alias("work mail");
    s.replace_scene(Scene::new(scope, vec![primary.clone(), other.clone()]).unwrap());
    finish(&mut s, "personal mail");
    assert_eq!(s.view().hits().len(), 1);
    assert_eq!(s.view().clarification(), Some(Clarification::SameLabel));
    assert!(s.view().ticket().is_none());
    for unavailable in [other.clone().hidden_or_disabled(), other.blocked()] {
        s.replace_scene(Scene::new(scope, vec![primary.clone(), unavailable]).unwrap());
        finish(&mut s, "personal mail");
        assert_eq!(s.view().decision(), Decision::Confirm);
        assert_eq!(s.view().clarification(), None);
    }
}

#[test]
fn a_prefix_cannot_hide_a_lower_shared_alias_or_a_truncated_list() {
    let scope = batto::fixture::DEMO_SCOPE;
    let mut nodes = vec![
        Node::new(1, Role::Tab, "Team settings"),
        Node::new(2, Role::Tab, "North office").alias("support team"),
        Node::new(3, Role::Tab, "South office").alias("support team"),
    ];
    let mut s = Session::new(Scene::new(scope, nodes.clone()).unwrap());
    finish(&mut s, "team");
    assert_eq!(s.view().hits()[0].id, 1);
    assert_eq!(s.view().clarification(), Some(Clarification::SharedAlias));
    assert!(s.model_request(Duration::from_secs(1)).is_err());
    finish(&mut s, "team settings");
    assert_eq!(s.view().decision(), Decision::Confirm);
    nodes.extend((4..=9).map(|i| Node::new(i, Role::Tab, &format!("Team {i}"))));
    s.replace_scene(Scene::new(scope, nodes).unwrap());
    finish(&mut s, "team");
    assert_eq!(s.view().clarification(), Some(Clarification::Refine));
    assert!(s.model_request(Duration::from_secs(1)).is_err());
    assert!(s.view().ticket().is_none());
    let mut broad = vec![Node::new(1, Role::Tab, "Team")];
    broad.extend((2..=9).map(|i| Node::new(i, Role::Tab, &format!("Team {i}"))));
    s.replace_scene(Scene::new(scope, broad).unwrap());
    finish(&mut s, "team");
    assert_eq!(s.view().decision(), Decision::Confirm);
    assert_eq!(s.view().clarification(), None);

    let stronger = Scene::new(
        scope,
        vec![
            Node::new(1, Role::Tab, "Team settings").alias("support team"),
            Node::new(2, Role::Tab, "Other").alias("support team"),
        ],
    )
    .unwrap();
    s.replace_scene(stronger);
    finish(&mut s, "team");
    assert_eq!(s.view().clarification(), Some(Clarification::SharedAlias));
    assert!(s.model_request(Duration::from_secs(1)).is_err());
}

#[test]
fn detached_experiment_scores_once_without_influencing_the_app() {
    let mut challenge = batto::fixture::TrialPair::new(
        "downloads or contacts",
        "Downloads",
        "Contacts",
        Duration::from_secs(1),
    )
    .unwrap();
    let mut s = Session::new(challenge.scene().clone());
    finish(&mut s, "downloads or contacts");
    assert!(s.model_request(Duration::from_secs(1)).is_err());
    assert!(challenge.body().contains("downloads or contacts"));
    assert_eq!(challenge.score(r#"{"pick":2}"#), Ok(Some(2)));
    assert_eq!(challenge.score(r#"{"pick":2}"#), Err(Error::Expired));
    assert!(s.view().hint().is_none() && s.view().ticket().is_none());
    assert!(s.selected().is_none());
    let mut bad = batto::fixture::TrialPair::new(
        "work inbox",
        "North inbox",
        "South inbox",
        Duration::from_secs(1),
    )
    .unwrap();
    assert_eq!(bad.score(r#"{"pick":3}"#), Err(Error::InvalidReply));
    assert_eq!(bad.score(r#"{"pick":0}"#), Err(Error::Expired));
}

#[test]
fn advancing_speech_rejects_old_turn_duplicate_and_late_callbacks() {
    let (mut s, _) = setup();
    let old = s.begin();
    s.update(&old, 1, Stage::Partial, "open reddit").unwrap();
    let req = s.model_request(Duration::from_secs(1)).unwrap();
    s.update(&old, 3, Stage::Final, "open profile").unwrap();
    assert!(req.cancelled());
    assert_eq!(s.accept(&req, r#"{"pick":1}"#), Err(Error::Expired));
    for seq in [1, 2, 3, 4] {
        assert_eq!(
            s.update(&old, seq, Stage::Final, "open settings"),
            Err(Error::Expired)
        );
    }
    assert_eq!(s.view().hits()[0].label, "Profile");
    s.begin();
    assert_eq!(
        s.update(&old, 10, Stage::Final, "open settings"),
        Err(Error::Expired)
    );
    assert_eq!(s.view().decision(), Decision::Idle);
}

#[test]
fn stale_live_snapshot_cannot_reuse_a_row_id() {
    let (mut s, live) = setup();
    finish(&mut s, "open settings");
    let ticket = s.view().ticket().unwrap().clone();
    let replacement = Scene::new(
        live.scope(),
        vec![Node::new(1, Role::Button, "Fake settings")],
    )
    .unwrap();
    assert_eq!(s.confirm(&ticket, &replacement), Err(Error::SceneChanged));
    assert_eq!(s.confirm(&ticket, &live), Err(Error::Expired));
    assert!(s.selected().is_none());
    s.replace_scene(replacement);
    assert!(s.view().ticket().is_none());
}

#[test]
fn tickets_do_not_cross_sessions_and_cancellation_is_final() {
    let (mut a, live) = setup();
    let mut b = Session::new(live.clone());
    finish(&mut a, "open settings");
    finish(&mut b, "open settings");
    let ticket = a.view().ticket().unwrap().clone();
    assert_eq!(b.confirm(&ticket, &live), Err(Error::Expired));
    assert!(b.view().ticket().is_some());
    a.cancel();
    assert_eq!(a.confirm(&ticket, &live), Err(Error::Expired));
    assert_eq!(a.view().decision(), Decision::Idle);
}

#[test]
fn a_model_can_suggest_but_never_act() {
    let (mut s, live) = setup();
    finish(&mut s, "open reddit");
    let req = s.model_request(Duration::from_secs(1)).unwrap();
    let wire = req.llama_request();
    assert!(wire.contains("grammar"));
    assert!(wire.contains("antigravity"));
    assert!(!wire.contains("delete"));
    assert!(!wire.contains("hidden"));
    assert_eq!(s.accept(&req, r#"{"pick":2}"#), Ok(Some(2)));
    assert_eq!(s.view().hint(), Some(2));
    assert_eq!(s.view().decision(), Decision::Choose);
    assert!(s.view().ticket().is_none());
    assert!(s.selected().is_none());
    assert_eq!(s.accept(&req, r#"{"pick":1}"#), Err(Error::Expired));
    assert!(s.model_request(Duration::from_secs(1)).is_err());
    s.choose(s.view().epoch(), 1).unwrap();
    let ticket = s.view().ticket().unwrap().clone();
    assert_eq!(s.confirm(&ticket, &live).unwrap().label, "r/Gemini");
}

#[test]
fn strict_decoder_rejects_invented_slots_commands_and_replays() {
    let (mut s, _) = setup();
    for raw in [
        "",
        "1",
        r#"{"op":"click","pick":1}"#,
        r#"{"pick":3}"#,
        r#"{"pick":01}"#,
        r#"{"pick":1,"pick":2}"#,
        r#"{"pick":-1}"#,
        r#"{"pick":"2"}"#,
        r#"{"pick":1} trailing"#,
        r#"{"pick":1.0}"#,
        r#"{"pick":1,"text":"anything"}"#,
    ] {
        finish(&mut s, "open reddit");
        let req = s.model_request(Duration::from_secs(1)).unwrap();
        assert_eq!(s.accept(&req, raw), Err(Error::InvalidReply), "{raw}");
        assert_eq!(s.accept(&req, r#"{"pick":1}"#), Err(Error::Expired));
        assert!(s.selected().is_none());
        assert!(s.view().ticket().is_none());
    }
    finish(&mut s, "open reddit");
    let req = s.model_request(Duration::from_secs(1)).unwrap();
    assert_eq!(s.accept(&req, r#"{"pick":0}"#), Ok(None));
    assert!(s.view().hint().is_none());
}

#[test]
fn no_prompt_can_resurrect_an_expired_response() {
    let (mut s, _) = setup();
    finish(&mut s, "open reddit");
    let req = s.model_request(Duration::ZERO).unwrap();
    assert!(req.cancelled());
    assert_eq!(s.accept(&req, r#"{"pick":2}"#), Err(Error::Expired));
    finish(&mut s, "open reddit");
    let active = s.model_request(Duration::from_secs(1)).unwrap();
    s.replace_scene(demo_scene());
    assert!(active.cancelled());
    let req = {
        let (mut other, _) = setup();
        finish(&mut other, "open reddit");
        other.model_request(Duration::from_secs(1)).unwrap()
    };
    assert!(req.cancelled());
}

#[test]
fn policies_and_visibility_come_from_the_scene() {
    let (mut s, _) = setup();
    for query in [
        "click delete account",
        "archive payroll",
        "send settings",
        "open checkout",
        "buy",
        "confirm",
        "no settings",
        "please no settings",
        "open no profile",
        "open profile no no settings",
    ] {
        finish(&mut s, query);
        assert_eq!(s.view().decision(), Decision::Blocked, "{query}");
        assert!(s.view().ticket().is_none());
        assert!(s.model_request(Duration::from_secs(1)).is_err());
    }
    for query in [
        "hidden journal",
        "disabled channel",
        "",
        "open",
        "no",
        "open settings actually",
        "open profile and settings",
        "open settings then profile",
    ] {
        finish(&mut s, query);
        assert!(s.view().hits().is_empty(), "{query}");
        assert!(s.view().ticket().is_none());
    }
}

#[test]
fn negation_revokes_any_pending_advice() {
    let (mut s, _) = setup();
    let turn = s.begin();
    s.update(&turn, 1, Stage::Partial, "open reddit").unwrap();
    let req = s.model_request(Duration::from_secs(1)).unwrap();
    s.update(&turn, 2, Stage::Final, "no settings").unwrap();
    assert_eq!(s.view().decision(), Decision::Blocked);
    assert!(s.view().hits().is_empty());
    assert!(s.view().ticket().is_none());
    assert!(req.cancelled());
    assert_eq!(s.accept(&req, r#"{"pick":1}"#), Err(Error::Expired));
}

#[test]
fn duplicate_labels_fuzzy_guesses_and_partial_names_do_not_get_a_ticket() {
    let (mut s, _) = setup();
    for query in [
        "open project",
        "open set",
        "open settigns",
        "open profile or missing",
    ] {
        finish(&mut s, query);
        assert_eq!(s.view().decision(), Decision::Choose, "{query}");
        assert!(s.view().ticket().is_none());
    }
    assert!(s.selected().is_none());
}

#[test]
fn invalid_new_input_invalidates_preview_not_previous_selection() {
    let (mut s, live) = setup();
    finish(&mut s, "open profile");
    let ticket = s.view().ticket().unwrap().clone();
    s.confirm(&ticket, &live).unwrap();
    let turn = s.begin();
    s.update(&turn, 1, Stage::Partial, "settings").unwrap();
    assert_eq!(
        s.update(&turn, 2, Stage::Final, &"𐐷".repeat(4096)),
        Err(Error::InvalidInput)
    );
    assert!(s.view().hits().is_empty());
    assert_eq!(s.selected().unwrap().label, "Profile");
}

#[test]
fn ambiguous_or_malformed_scene_data_is_rejected_at_ingress() {
    let scope = Scope {
        surface: 1,
        document: 1,
        revision: 1,
    };
    let n = Node::new(1, Role::Button, "Settings");
    assert!(Scene::new(scope, vec![n.clone(), n.clone()]).is_err());
    for label in ["", " ", "x\nz", "\u{202e}not safe", "\x1b[2J"] {
        assert!(Scene::new(scope, vec![Node::new(1, Role::Button, label)]).is_err());
    }
    let scene = Scene::new(
        scope,
        vec![n.clone(), Node::new(2, Role::Button, "Settings")],
    )
    .unwrap();
    let mut s = Session::new(scene);
    finish(&mut s, "settings");
    assert_eq!(s.view().decision(), Decision::Choose);
}
