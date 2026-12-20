> Historical planning notes for the early routing fixture. See [the Windows guide](windows.md) for the current release.

# What counts as a working BATTO build?

The goal is a fast, keyboard-accessible Windows and Linux launcher that can understand progressively revised speech. The current fixture answers a narrower question: can a short command move the highlight safely and predictably while the user changes their mind?

| Workstream | Baseline status | Next proof before claiming support |
| --- | --- | --- |
| Resident accessibility index | Exercised on immutable fixture snapshots | Replay incremental updates, removals, duplicated names, relabels, navigation and scoped identities from a disposable test surface. Profile at realistic sizes before replacing the simple scorer. |
| Typed launcher, preview and cancel | Windows fixture CLI verified | Test keyboard accessibility, focus loss, unambiguous choice, high contrast and reduced motion in a native UI. A dormant tray state, a short list and a compact HUD should show exactly what is active. |
| Activation and streaming speech | Generated levels + independent scripted partials verified on Windows | Check a real offline recognizer using approved prerecorded clips first. Then test explicit push-to-talk with separately consented local capture, visible armed/recording states and a hard stop. |
| Other activation modes | Design only | Only after opt-in, local VAD and wake-word tests. Keep tap-to-toggle and hands-free disabled by default. Measure false activations, echo, ambient media and memory retention. Never treat silence as consent. |
| Search across apps and tabs | Fixture labels only | Add approved catalog sources independently; keep window, tab and action identities distinct. Ask before history/bookmark use. Do not read browser profile stores by default. Generate deep-link previews from an allowlist only, with no speculative opens or prefetch. |
| Browser assistance | 15 isolated headless fixture checks passed; no real tabs | Test [Windows UI Automation first](browser.md) on a disposable desktop. Prove the precise foreground document, selected item, control and focus. An optional extension is a separate grant, not the default. |
| Desktop accessibility | Not connected | Evaluate Windows UI Automation and Linux AT-SPI/portal support independently on a dedicated test application. Honor Wayland permissions. Do not fall back to arbitrary screen-coordinate input. |
| Small models | [Two real local trials](trials.md) failed quality gates | Require fewer false suggestions, fewer missed requests and lower prompt latency. Keep inference optional and outside the common path. See [model plan](models.md). |
| Spoken hints and one-frame assistance | [Design only](candidates.md); off by default | Use independent local grants. Verify zero ambient capture, no feedback commands, per-frame revocation and no change to selection authority. |
| Optional OpenRouter and other cloud adapters | Not connected | Require separate explicit service and data consent, endpoint allowlisting, spending limits, redaction, cancellation and tested no-fallback behavior. No keys in project files or logs. Never send a screenshot or speech by default. |
| Optional agent interface | Not exposed | Design a permissioned local read-only catalog of approved fixture capabilities first. Do not delegate execution or credentials. |
| Distribution | Private Windows test binary only | Repeat regression and platform gates on Windows and Linux; verify licenses, packaging, installation, update rollback and artifact integrity. Publish only after explicit review. |

## Sequencing

1. Keep the fixture and deterministic tests small enough to rerun offline. Keep the tested ingress seam independent of device dependencies.
2. Prove one end-to-end path on an isolated surface. Compare typed control to a locally tested recognizer and then a reranker on the same workload. Correlate trace points by generation without saving raw speech or transcripts.
3. Measure real frame-to-preview, final-to-confirmation and confirmation-to-effect latency. Treat the source specification's sub-millisecond lookup and sub-400 ms speech-end goals as targets to measure, never as facts.
4. Expand adapters one capability at a time after user-controlled opt-in and independent platform validation. Keep failures reversible. Destructive, payment, credential and outbound actions remain out of scope for this fixture.

Rust is the default implementation language. Consider a native inference library only after a profile separates model compute, queue contention and transport overhead. C++ FFI introduces lifetime, packaging and cancellation risks; a slower or unproven path does not justify it.
