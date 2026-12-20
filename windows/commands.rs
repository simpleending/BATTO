//! Compile whole utterances to fixed catalog entries, never to user-supplied URLs.
use std::collections::BTreeMap;

pub fn command_table() -> String {
    let mut routes = BTreeMap::new();
    let mut add = |phrase: String, item: &'static str| {
        assert!(routes.insert(phrase, item).is_none());
    };
    add("write this".into(), "Focus composer");
    let search = ["search", "search bar", "search field", "search box"];
    let composer = [
        "composer",
        "reply field",
        "reply box",
        "message box",
        "chat box",
    ];
    for (target, nouns) in [
        ("Focus search", &search[..]),
        ("Focus composer", &composer[..]),
    ] {
        for noun in nouns {
            for verb in [
                "focus",
                "focus the",
                "go to the",
                "jump to the",
                "put the cursor in the",
            ] {
                add(format!("{verb} {noun}"), target);
            }
        }
    }
    for (name, target) in [
        ("git hub", "GitHub"),
        ("github", "GitHub"),
        ("reddit", "Reddit"),
        ("pull requests", "Pull requests"),
        ("my pull requests", "Pull requests"),
        ("the pull requests", "Pull requests"),
        ("github pull requests", "Pull requests"),
        ("git hub pull requests", "Pull requests"),
        ("my github pull requests", "Pull requests"),
        ("reddit codex", "Codex Reddit"),
        ("codex reddit", "Codex Reddit"),
        ("the codex reddit", "Codex Reddit"),
        ("codex subreddit", "Codex Reddit"),
        ("the codex subreddit", "Codex Reddit"),
        ("r slash codex", "Codex Reddit"),
        ("codex on reddit", "Codex Reddit"),
    ] {
        for verb in ["open", "go to", "show", "take me to"] {
            add(format!("{verb} {name}"), target);
        }
    }
    for (side, target) in [("left", "Left half"), ("right", "Right half")] {
        for action in [
            "move window",
            "move this window",
            "snap window",
            "snap this window",
            "snap",
        ] {
            add(format!("{action} {side}"), target);
        }
    }
    for phrase in ["restore window", "restore this window", "undo window move"] {
        add(phrase.into(), "Restore window");
    }
    for phrase in [
        "close this pull request",
        "close pull request",
        "close this pr",
        "review close pull request",
    ] {
        add(phrase.into(), "Review close pull request");
    }
    routes
        .into_iter()
        .map(|(phrase, target)| format!("{target}|{phrase}\n"))
        .collect()
}
