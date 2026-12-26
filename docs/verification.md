# Windows release verification · 0.3.6

The voice update passed 2,726 Windows assertions, 74 isolated launcher checks and 42 Rust tests. The [noise replay](windows-speech-trials.md) produced two clear, exact transcripts in each of 24 sustained-tone pairs and eight quieter pairs. The launcher fixture interrupted a command, verified one reconnect and checked two fresh commands over a hum. A second rapid interruption stopped capture.

These checks used generated audio and simulated device loss. Physical microphones, Bluetooth reconnection and long-running false activation rates still need real-world testing.

## Browser checks from the 0.3.5 candidate

On Windows, Firefox 162.0.2 and Brave 1.101.67 ran from disposable copies. Chrome 159 and Edge 159 used separate test profiles. All four selected a uniquely named tab through the parser and native accessibility controls. With Always listening and Auto, synthesized speech moved one tab right and back, opened a third tab in the named browser and cancelled or confirmed a close. A stale “yes” could not close a different tab. The last remaining tab stayed open.

The tests used local pages on noninteractive desktops and registered the disposable programs only in the test catalog. They did not measure live microphone accuracy, first-run setup, foreground focus, vertical tabs or every browser theme. Tab titles were supplied directly to the parser for the named selection check. See the [background test commands](navigation.md#repeatable-background-checks).

## Previous Windows release · 0.3.4

Windows Speech recognized generated requests to open GitHub in Chrome, a new tab in Edge, an example.com address in Edge and a Python subreddit in Chrome. Parser checks also covered browser-first wording, aliases, preserved URL case and conflicting browser names. The speech suite reported 2,690 assertions. These are repeatable examples, not a measure of real-world word accuracy.

On separate private Windows desktops, Chrome 159, Edge 159 and Playwright Chromium 159 each switched forward and back without an Auto prompt. A stale “yes” after a tab change left both original tabs open. Each browser opened a third tab, waited for approval to close it, accepted a cancellation and then closed it after a fresh request and “yes”. A separate check verified that the last remaining tab could not be closed. Chrome exposed two documents on New Tab. The tab-only fallback successfully verified the native tab without choosing either document.

The fixtures checked the private desktop, process, window and local test pages in place of the interactive foreground check. They used generated audio and temporary browser profiles. The separate Chrome and Edge voice suites covered push to talk, wake word, continuous listening, confirmation, Stop and Escape. Firefox and Brave launch tests inspected executable and argument selection with simulated catalog entries. Neither application was installed for a live launch.

## Previous Windows release · 0.3.3

On an isolated Windows desktop, we raised WPF click and drag events on the real controls. Double-clicking the pill left one visible launcher with the microphone indicator on. We sampled the moving glass surface, collapsed the launcher, checked the bar’s position and size, then verified that a generated command ran once. We also checked idle expansion with the mic off, reopening during collapse, minimizing, Stop and Escape. These checks don’t measure perceived smoothness or physical mouse timing across displays.

The installed US English Windows Speech recognizer accepted generated samples of “open a new Chrome tab”, “open a new tab in Chrome”, “new tab in Chrome” and “open a new tab in Edge”. A weak “new tab” waited for “yes”. Negative requests and “bring up a new tablet” took no action. “Open Antigravity” resolved to the installed app once in the test host, which intercepted the launch.

In disposable Chrome 159 and Edge 159 profiles, a spoken request in Always listening with Auto opened one tab and preserved both fixture tabs. Changing tabs during speech or before approval canceled the old request. The tests used local pages with a substituted foreground check and generated audio. We did not test a physical microphone, personal tabs or every speaker’s voice.

We also checked 42 Rust tests, 2,620 Windows assertions including generated speech, and the bundled Potion helper’s startup, cancellation, replacement and shutdown in an extracted ZIP.

## Previous Windows release · 0.3.2

We ran the installed US English Windows Speech recognizer with generated audio on isolated Windows desktops. In disposable Chrome 159 and Edge 159 profiles, Always listening with Auto opened exactly one selected tab and kept both original fixture tabs. The requests were “new tab in Chrome” and “open a new tab in Edge”. Switching tabs during speech or before approval canceled the old request. Tests used local pages and substituted the foreground check. No personal tabs or physical microphone were involved.

We verified the installed Antigravity executable path and launch arguments. A test host intercepted the app launch after recognition. “Open Antigravity”, “launch Antigravity”, “open Reddit” and “open the Codex Reddit” reached the intended destinations in that host. Two negated requests triggered no launch. Windows Speech missed “new tab” and “open a new Chrome tab” in this run. Try “open a new tab in Chrome”. These samples cannot predict accuracy for a particular speaker.

| Measurement | Chrome | Edge |
| --- | ---: | ---: |
| Direct scroll and focus checks | 24/24 | 24/24 |
| Median from closing test audio to the first page event | 43 ms | 36 ms |
| Median from closing test audio through verification | 76 ms | 68 ms |
| Semantic lookup through verified focus, one sample | 94 ms | 107 ms |

On a separate WPF button, 18 trials measured a median of 77.5 ms from starting semantic lookup to the focus event and 216.5 ms through verification (155–587 ms). The button was never invoked. An experiment fetching fewer accessibility properties improved the first batch but lost ground when test order reversed, so we kept the existing properties. These timings exclude speaking, microphone capture and silence detection.

The Windows suite passed 2,602 assertions including generated speech and 69 desktop orchestration assertions. The fixture exercised WPF drag and click events, minimizing during listening, and returning to the launcher. All 42 Rust tests passed. All 13 extracted files matched the staged package, and the extracted executable passed the local Potion helper lifecycle checks.

## Previous Windows release · 0.3.1

On an isolated Windows x64 desktop, a fresh profile verified Potion automatically with the microphone off. The Windows folder picker opened and cancelled without a mic test. All 13 files extracted from the release ZIP matched the staged files byte for byte. In that extracted app we opened **Settings → Voice → Models** and ran both helpers. Potion identified Calculator and Needle identified the reply field from fixed examples.

The same WPF button took 2,378, 2,300 and 2,308 ms from semantic lookup to verified focus before the change. The blocking Windows focus call accounted for about two seconds. Using the accessibility provider’s focus-only action where supported brought those times to 379, 317 and 312 ms. The median fell from 2,308 to 317 ms. The button was never invoked.

In disposable browser profiles, one semantic lookup through verified focus took 317 ms in Chrome and 340 ms in Edge. Each browser also verified all 24 direct scroll and focus requests. From closing the test audio stream to the first page event, the median was 33 ms in Chrome and 37 ms in Edge. These benchmarks exclude speech and endpoint detection. The isolated desktops substitute the foreground check. We did not test a physical microphone or personal browser tabs.

The Windows suite passed 2,472 assertions including generated speech, 45 local file checks and 62 desktop checks. An initial shortcut registration test failed during concurrent desktop tests. It passed alone and again in the serialized release run. The portable Rust suite passed 42 tests.

## Previous Windows release · 0.3.0

We tested on Windows x64 with generated US English speech and local pages on isolated desktops. We used disposable Chrome and Edge profiles. These tests substitute the foreground check and cannot verify a personal browser profile, the physical microphone, or behavior in every application.

- The Windows suite passed 2,463 assertions with generated speech. The desktop flow passed 61 checks including hiding, minimizing, reopening, stopping and rejecting stale approvals. The keyboard and field tests covered practice mode, draft undo, password rejection, a changed selection and Windows OCR on generated pixels.
- The standalone package opened with search and Settings accessible. All 13 archive entries matched the tested files byte for byte. The two model helpers and their licenses were unchanged. The portable Rust tests passed 42 cases on Windows.
- Chrome 159.0.8154.112 and Edge 159.0.4402.72 both passed numbered focus, correction by label, tab departure and return, cancellation during speech and dismissal of a pending approval after a tab change. Each browser verified 24 of 24 repeated scroll and focus actions without an edit or send.
- The [historical generated speech trials](windows-speech-trials.md) used a faster cutoff on navigation. The current gate reserves 240 ms for stop/cancel; other hands-free commands wait for 600 ms (wake/reply keep their normal 500 ms window). Longer pauses can still split corrections.

The following timings start when the test closes the audio stream. They exclude speech, the preceding silence, and initial target binding. The page recorded the first DOM event. The app separately verified the result through UI Automation. Each row combines twelve scroll and twelve focus requests.

| Browser | Page event median / p95 | Verified result median / p95 |
| --- | ---: | ---: |
| Chrome | 37 / 60 ms | 67.5 / 91 ms |
| Edge | 35 / 56 ms | 65.5 / 87 ms |

Matching arbitrary names can be much slower. In the separate Windows test, the first semantic lookup took 259 ms and the lookup plus focus of a native button took 2,428 ms. The second lookup took 104 ms. These are individual observations.

## Previous Windows release · 0.2.2

The navigation checks used generated US English speech on Windows and local pages in private Chrome and Edge profiles. No live microphone, personal tabs or external websites were used for these checks.

- The Windows suite passed 2,414 assertions. It tested typed links with paths, queries and fragments across all 1,435 bundled domain endings. This checks URL construction, not whether a site exists or is safe.
- In a development set of 11 spoken requests, exact destinations rose from 0 to 10 after changes to Windows Speech grammar and routing. On an expanded set, 15 of 18 matched. “Rust” became “Russ”, the final letter of a spelled “org” was misheard, and a multiword domain failed. “Open subreddit spelled R U S T” worked. These are development examples, not an independent accuracy estimate or a comparison of AI models.
- Both browsers scrolled and focused fields on the local test page. BATTO prepared the expected browser executable and exact HTTPS argument for `www.reddit.com/r/python/` and `example.com/about` after confirmation. The harness intercepted both launches. Switching tabs during a pending review canceled it, including after returning and saying “yes”. Earlier Edge attempts on a busy drive had startup and UI Automation timeouts. The same fixture passed on a less busy drive.
- The native workflow checked wake phrases, voice refusal, expanded review of long links, and typed links while Always listening stayed active. All 13 ZIP files matched after extraction and both packaged helpers passed their checks.

## Previous Windows release · 0.2.1

The tests use generated US English audio. They do not measure live microphone quality or guarantee recognition of an unfamiliar domain.

- On a private Windows desktop, speech opened BATTO, then showed Websites with no row selected. The test selected Chrome from “open Chrome”, “launch Chrome”, “open Google Chrome” and “Chrome”. It also selected GitHub, YouTube and the pull request list. A test receiver recorded the launch requests. Separate checks verified the executable and arguments without opening personal browser profiles.
- With Auto on, “open example dot com” waited for approval. “No” opened nothing. A new request followed by “yes” selected exactly one HTTPS destination. Ambiguous addresses, unexpected arguments and stale approvals failed the checks for opening.
- The speech suite passed 888 assertions. The Windows workflow also covered focus changes, corrections, microphone shutdown and tray controls. All 42 Rust tests, 118 Linux routing checks and the bundled helper checks passed.
- The 37-second film combines captures of BATTO’s native panels and voice bar with illustrated web pages and transitions. The browser checks used local fixture pages with disposable profiles.

## Previous Windows release · 0.2.0

These checks used synthetic English audio, private Windows desktops and local test pages. They do not measure a physical microphone, room noise or a person’s browser session.

- The launcher accepted one command with the panel hidden, one minimized and one after reopening and hiding again. The bar remained visible. Tray Stop, Escape and simulated session change stopped capture. Hiding the launcher did not restart it.
- The Windows shell returned the same icon for the Rust entry point and portable launcher. The layered panel and voice bar retained transparent corner pixels in both themes at 150% render scale. The test checks the window style and WPF output. It does not photograph a physical display.
- Chrome and Edge each ran “scroll down”, “a little more” and “focus search” in Always listening with Auto. The second scroll moved 40 pixels on each local page. Switching tabs during speech left both pages unchanged. The fixture detected no edits or sends.
- Rust tests, Windows voice and settings checks and both local helpers passed. The ZIP includes third-party notices and a separate SHA-256 checksum is published alongside it. The portable build is unsigned.

## Potion selection

The comparison alternated fresh local processes with the same requests and ordered labels. The first 24 cases informed the tuning. The next 30 were reserved for the comparison. The held-out set contained 20 targets and 10 cases without a unique answer.

| Threshold and minimum lead | Correct targets | Correct abstentions | Wrong selections | Missed targets | Median helper time |
| --- | ---: | ---: | ---: | ---: | ---: |
| 0.47 and 0.075 | 14 | 8 | 3 | 5 | 39.4 ms |
| 0.38 and 0.125 | 14 | 9 | 2 | 5 | 39.5 ms |

One additional abstention is a small improvement on a small sample. The updated selector still made two wrong choices. Inferred matches stay subject to the [control checks](models.md). Helper time includes process startup but excludes speech, UI discovery and focus. Clear navigation commands bypass these models.

# Baseline verification · 0.1.0-dev

**Windows x86_64 · 2026-12-16 09:39 +07 · AMD Ryzen AI MAX+ 392.** Rust 1.100.1 (20ddd0171), Cargo 1.100.1, stable MSVC target. Single Cargo build job. The commands in the [README](../README.md) ran offline with no third-party crates. No model, microphone, desktop, network or browser was opened.

## What passed

- 13 state/contract tests and 6 compiled-binary tests. No ignored or failing tests. The latter invoke only the built BATTO executable: they exercise demo, console, invalid argument handling, oversized input, one-use tickets, cancellation and the emitted model-request body.
- Clippy across all targets with warnings treated as errors.
- Release demo: partial Settings, explicit selection and undo; correction to Profile and cancellation; two Reddit alternatives with a human pick; blocked Delete Account.
- Probe body read back with an independent JSON parser. This validates JSON shape, not the behavior of an inference runtime.

| Permitted rows | Scene build, one sample | Cases | Unexpected confirmation offers | Median partial | p95 | p99 |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 14 | 0.041 ms | 34/34 | 0 | 0.70 µs | 1.20 µs | 1.60 µs |
| 174 | 0.052 ms | 34/34 | 0 | 2.40 µs | 4.50 µs | 5.30 µs |
| 1,014 | 0.320 ms | 34/34 | 0 | 11.70 µs | 22.60 µs | 27.50 µs |

The same 34 checked-in cases run at each size with extra numbered document rows. An expected result checks the decision and leading target IDs, or an empty result list where required. These are not independent held-out samples. There is no valid population-level accuracy claim.

The timer wraps one call to `Session::update` with a partial transcript and one decision read. It includes normalization, matching, shortlist allocation and state update; it excludes turn startup, transcript generation, display, model inference and execution. Each size has 1,024 warm updates cycling through the same phrases, including quick rejections, and nearest-rank percentiles. Every partial must produce zero tickets. Counts above exclude two blocked controls and two unavailable controls. Different machines, builds and inputs can change these times. Scene creation includes fixture construction and indexing and is not a process startup measurement.

## Reproducibility

The baseline source seal for the ten compilation inputs was `59384099FF99C4657DE297FA783E8492241FBECE1ACC7124AC0DF106F72EDE7E`, unchanged before and after testing. The release binary SHA-256 was `7070BFEBDF9A7A1B2427EEE1944E9E42CCF7CA167A710B67A7D4A1830BFEAD5B`. These identify that specific run, not a promise of byte-identical builds on other systems.

Source seal recipe: SHA-256 of the UTF-8 bytes of lines `path=UPPERCASE_SHA256_OF_FILE_BYTES` joined by LF, no trailing newline. In order: `Cargo.toml`, `Cargo.lock`, `src\index.rs`, `src\model.rs`, `src\lib.rs`, `src\fixture.rs`, `src\bench.rs`, `src\main.rs`, `tests\contract.rs`, `tests\cli.rs`. Documentation and the separate landing are not inputs.

## Not measured

On Linux x86_64, use the same offline commands with a local Rust toolchain and linker. Verify the Unix invalid-argument branch and console UTF-8 output. Neither Linux nor alternate Rust versions were executed in this run. No real speech, inference, native accessibility, graphics, browser, end-to-end latency or hardware acceleration has been verified.

### Isolated scroll provider checks

On Windows x64 with the .NET Framework SDK and Python 3, run from the repository root:

    .\windows\tests\check.ps1 -ScrollScope

This opt-in test builds a fictional two-pane WPF application and starts it on a new private desktop without switching to that desktop. It exercises real UI Automation scroll providers, including delayed/staged movement, half-page distance, endpoint verification, focused pane identity, repeat offsets and cancellation. It does not start BATTO, open the microphone, use a browser profile, or send keyboard or wheel input. This is a native fixture, not a claim that every third-party browser or provider behaves identically.

### Synthetic capture-onset check

On Windows, run `.\windows\tests\check.ps1 -CapturePreRoll` for bounded, fabricated PCM checks. This test verifies pre-roll byte retention, the unmodified direct wake limit, single-turn padding metadata and unchanged pending-reply/turn reset boundaries. It does not use a microphone, launch an application or authorize any action. Synthetic checks do not measure the initial hardware capture delay or guarantee recognition of very quiet speech.
