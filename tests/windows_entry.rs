#![cfg(windows)]
use std::process::Command;

#[test]
fn windows_help_leads_to_the_app_and_distinguishes_the_fixture() {
    let out = Command::new(env!("CARGO_BIN_EXE_batto"))
        .arg("--help")
        .output()
        .unwrap();
    assert!(out.status.success());
    let help = String::from_utf8(out.stdout).unwrap();
    assert!(help.contains("batto app"), "{help}");
    assert!(help.contains("fixture"));
    assert!(help.contains("Ctrl+Space"));
}

#[test]
fn never_accept_a_command_as_an_app_argument() {
    let out = Command::new(env!("CARGO_BIN_EXE_batto"))
        .args(["app", "open notepad"])
        .output()
        .unwrap();
    assert_eq!(out.status.code(), Some(2));
}
