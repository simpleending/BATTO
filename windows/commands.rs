//! Compile whole utterances to fixed catalog entries, never to user-supplied URLs.
use std::collections::BTreeMap;

// Speech seeds only. Free-form labels, ordinals and scopes resolve against the live window.
pub fn guided() -> String {
    let mut words: Vec<String> = [
        "show numbers",
        "show all numbers",
        "show grid",
        "show links",
        "show headings",
        "show reply boxes",
        "show inputs",
        "show buttons",
        "show results",
        "more numbers",
        "clear numbers",
        "hide numbers",
        "show the second one",
        "the second one",
        "point there",
        "that one",
        "focus it",
        "open it",
        "read this area",
        "next heading",
        "next match",
        "previous match",
        "find on page",
        "go back",
        "go forward",
        "zoom in",
        "zoom out",
        "reset zoom",
        "next tab",
        "previous tab",
        "last tab",
        "switch to the next tab",
        "go to the previous tab",
        "show tabs",
        "scroll to top",
        "scroll to bottom",
        "scroll back",
        "scroll down half a page",
        "scroll up half a page",
        "scroll sidebar down",
        "scroll sidebar up",
        "again",
        "what can i say",
        "what can i say here",
        "practice commands",
        "only this app",
        "all apps again",
        "rewrite this",
        "make it shorter",
        "undo that change",
        "spell it",
        "remember that spelling",
        "show timings",
        "voice preferences",
        "circle it",
        "mark that",
        "what does this do",
        "review my pull requests",
    ]
    .into_iter()
    .map(String::from)
    .collect();
    for n in [
        "one", "two", "three", "four", "five", "six", "seven", "eight", "nine",
    ] {
        for verb in ["show", "focus", "open", "number", "monitor", "grid"] {
            words.push(format!("{verb} {n}"));
        }
        words.push(format!("switch to tab {n}"));
        words.push(format!("go to tab {n}"));
    }
    for n in [
        "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "last",
    ] {
        words.push(format!("go to the {n} tab"));
        words.push(format!("switch to the {n} tab"));
    }
    words.join("\n")
}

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
