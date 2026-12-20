use std::{
    io::Write,
    process::{Command, Stdio},
};

fn run(args: &[&str], stdin: &str) -> String {
    let mut child = Command::new(env!("CARGO_BIN_EXE_batto"))
        .args(args)
        .stdin(Stdio::piped())
        .stdout(Stdio::piped())
        .stderr(Stdio::piped())
        .spawn()
        .unwrap();
    child
        .stdin
        .take()
        .unwrap()
        .write_all(stdin.as_bytes())
        .unwrap();
    let out = child.wait_with_output().unwrap();
    assert!(
        out.status.success(),
        "{}",
        String::from_utf8_lossy(&out.stderr)
    );
    String::from_utf8(out.stdout).unwrap()
}

#[test]
fn built_binary_replays_and_undoes() {
    let result = run(&["demo"], "");
    assert!(result.contains("Selected Settings in fixture only."));
    assert!(result.contains("Undo: restored. Current selection: none."));
    assert!(result.contains("Selected r/Antigravity in fixture only."));
    assert!(result.contains("Blocked."));
    assert_eq!(result.matches("Selected ").count(), 2);
}

#[cfg(any(unix, windows))]
#[test]
fn rejects_non_unicode_arguments_without_panicking() {
    #[cfg(windows)]
    let arg = {
        use std::os::windows::ffi::OsStringExt;
        std::ffi::OsString::from_wide(&[0xd800])
    };
    #[cfg(unix)]
    let arg = {
        use std::os::unix::ffi::OsStringExt;
        std::ffi::OsString::from_vec(vec![0xff])
    };
    let out = Command::new(env!("CARGO_BIN_EXE_batto"))
        .arg(arg)
        .output()
        .unwrap();
    assert_eq!(out.status.code(), Some(2));
    assert!(out.stdout.is_empty());
    assert!(String::from_utf8_lossy(&out.stderr).contains("Invalid command encoding"));
}

#[test]
fn typed_console_consumes_exactly_one_explicit_commit() {
    let result = run(
        &["console"],
        "open set\n:final open settings\n:confirm 2\n:confirm 3\n:confirm 3\n:quit\n",
    );
    assert!(result.contains("Preview only"));
    assert!(result.contains("Confirm with :confirm 3."));
    assert_eq!(result.matches("Rejected: Expired.").count(), 2);
    assert_eq!(
        result.matches("Selected Settings in fixture only.").count(),
        1
    );
}

#[test]
fn printed_request_is_constrained_and_contains_no_unrelated_rows() {
    let body = run(&["probe"], "");
    assert_eq!(body.lines().count(), 1);
    assert!(
        body.contains(r#""grammar":"root ::= \"{\\\"pick\\\":\" [0-2] \"}\"""#),
        "{body}"
    );
    assert!(!body.contains("checkout"));
    assert!(body.contains(r#""stream":false"#));
    assert!(body.contains(r#""cache_prompt":false"#));
}

#[test]
fn suggestion_and_choice_are_not_confirmation() {
    let result = run(
        &["console"],
        ":final open reddit\n:ask\n:answer 2 {\"pick\":2}\n:pick 2 1\n:cancel\n:confirm 3\n:quit\n",
    );
    assert!(result.contains("(suggestion)"));
    assert!(result.contains("Confirm with :confirm 3."));
    assert!(result.contains("Rejected: Expired."));
    assert!(!result.contains("Selected "));
}

#[test]
fn explicit_alternatives_stay_user_only_in_the_console() {
    let output = run(
        &["console"],
        ":final settings or profile\n:ask\n:answer 2 {\"pick\":1}\n:pick 2 2\n:confirm 3\n:quit\n",
    );
    assert!(output.contains("You named alternatives."));
    assert!(output.contains("Rejected: NotAvailable."));
    assert!(output.contains("Rejected: Expired."));
    assert!(!output.contains("\"prompt\"") && !output.contains("(suggestion)"));
    assert!(output.contains("Selected Profile in fixture only."));
}

#[test]
fn oversized_line_is_drained_and_revokes_any_live_ticket() {
    let input = format!(
        ":final open settings\r\n:confirm 2{}\n:confirm 2\n:quit\n",
        " ".repeat(640)
    );
    let result = run(&["console"], &input);
    assert!(result.contains("Rejected: InvalidInput"));
    assert!(result.contains("Rejected: Expired"));
    assert!(!result.contains("Selected "));
}
