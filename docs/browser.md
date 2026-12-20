# Browser control, without a mandatory extension

**Implemented:** two narrowly typed effects on one controlled fixture. **Not implemented or proven:** native Windows UI Automation (UIA), speech recognition, arbitrary websites, Chrome/Edge user profiles or system-wide input control. No permission is granted by installing a binary.

## What the two commands mean

| Utterance | Required evidence | Proposed effect |
| --- | --- | --- |
| `reply` | One explicitly selected item with one eligible Reply control under it | Open only its local reply editor. Verify that editor receives and keeps focus. |
| `write this` | Exactly one eligible message composer | Focus it. Never set its value or send a message. |

A name alone is insufficient. Hidden, unavailable, disabled or unrelated controls must not compete. A tie stops at ambiguity. Missing selection, no editor and unsupported requests produce no operation. A presentation layer may ask a user to make a new explicit selection; it may not silently use a model's guess.

`src/browser.rs` snapshots one owner-provided fixture. Every target document, active window, selection, focus, or relevant tree change must mint a fresh snapshot or revoke the grant. A change away and back is a change. Scope identity includes the host's fresh process/window + document identity and a monotonic revision; short row IDs and visible names are never enough. The internal ticket is one-use, bound to that exact snapshot and consumed only by a separate trusted UI gesture. The one-shot `thread_fixture` example has a fixed text protocol for synthetic tests only. It is not a public IPC service or authentication mechanism.

## Evidence • Windows, 2026-12-16

The Rust gate passed eight browser-specific tests. A separate offline integration run loaded [the original local thread](../fixtures/thread.html) into sandboxed Chromium headless shell 156.0.8078.4 via a fresh Playwright 1.64.1 test profile. It used no extension, browser server, external URL or existing session. Source hash of HTML: `E97A7AA4F525AE29E01BFFF7C5911BAE8B1BC19868005E52C8D43D3FB3A06ED7`. Rust example binary: `C6DA3DEAB39F4FD86F83D3196BBF2115EA8CF00EFFF86F56C18E7BAC88EF7C4F`. Isolated QA host: `2C4D5FD8307785C7ADF1C5E8FD5EE590D4B0894334D39238CD26EFD3B75AC0A6`.

- Three positive cases: the single editor, Reply on selected message 22, and Reply on message 11 after user selection. The host revalidated the snapshot in the same DOM task as applying the specific approved operation. The focused element and `document.hasFocus()` were checked immediately and after two frames with the HUD present and not focusable.
- Four negative cases: no selected message, two editors, a send request and cancellation. No textarea gained focus.
- Five pending confirmations expired after a changed selection, an away-and-back selection, disabling the editor, replacing the same page's document, or switching the fixture host's selected page.
- Three held final transcripts expired before new requests on a changed selection, away-and-back selection, or changed host page. These are synthetic identity checks, not a test of native OS tab-switch events.

Result: **15/15** with zero routed requests, text edits, sentinel Send attempts or page errors. Positive test-body samples were 100.15, 69.88 and 60.46 ms respectively. These include process startup, IPC, browser automation and two presentation frames. They are not production or speech-to-focus measurements. The test used only a fixed local page; no live provider or site was activated.

## Native acceptance gate

[Chrome documents native Windows UIA by default from Chrome 138](https://developer.chrome.com/blog/windows-uia-support-update). This justifies testing a no-extension path first. It does not guarantee that a particular release, enterprise configuration, custom editor or site exposes adequate semantics. Test installed Chrome and Edge builds independently. [Headless Chromium](https://developer.chrome.com/docs/automation-and-testing/headless) does not display windows, so passing headless focus checks does not establish desktop keyboard focus.

1. Use only a separately approved, disposable interactive Windows guest/test desktop with networking disabled, a new profile, and this inert fixture. Nothing on an existing user's desktop. No ambient desktop scan, browser history, cookies, screen capture, accessibility flags or elevated privileges.
2. Bind only the explicitly selected, owned [window handle](https://learn.microsoft.com/en-us/windows/win32/winauto/uiauto-obtainingelements) to an expected process lifetime. Scope the bounded accessibility lookup to its active document. Never read password values or unrelated page body text. If the current tab/document identity cannot be verified, abstain.
3. Allow only positively identified editable controls or a verified fixture-specific Reply button. A general UIA button labelled Reply can have side effects; its text alone cannot authorize invocation. Revalidate foreground, document, selection, editability, visibility, epoch and identity immediately before the action. Reject even a transient loss of authority.
4. Keep the visual HUD nonactivating. Confirm focus with [the native provider](https://learn.microsoft.com/en-us/windows/win32/api/uiautomationclient/nf-uiautomationclient-iuiautomationelement-setfocus) **and** independent fixture readback after repaint; confirm no edit, submit, network request, or accidental focus elsewhere. Undo must not discard user drafts. Do not assume that a successful API call proves effect.
5. Measure capture→final, final→lookup, permission delay, user confirmation→provider action, and action→confirmed focus. Report end-of-speech→confirmed focus separately, including the wait for deliberate approval. Report n, p50, p95, missed targets, false proposals, lost focus and unintended effects. Compare exact browser version, accessibility provider, driver, and warm/cold behavior. Do not infer these numbers from Rust-only timing.

If exposed semantics are inadequate, offer a **separate, optional** [activeTab](https://developer.chrome.com/docs/extensions/develop/concepts/activeTab) bridge only after user activation. The browser's same-origin grant may outlast a page, but BATTO's grant must end on every new document, reload, selection or tab change. No site-wide credentials or silent fallback. Linux [AT-SPI](https://gnome.pages.gitlab.gnome.org/at-spi2-core/libatspi/) and macOS [Accessibility](https://developer.apple.com/documentation/applicationservices/axuielement) require separate provider and permission tests; they are not Windows equivalence claims.
