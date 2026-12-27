# BATTO reliability tests

Run the commands from the repository root on Windows with the existing .NET Framework build tools. Set `CARGO_TARGET_DIR` to a fresh private output folder when preserving a baseline.

## Offline checks

```powershell
.\windows\tests\check.ps1 -Evaluations
cargo test --offline --locked --test evaluations
```

The Windows runner registers the methods independently from case generation. Each large group must reach 1,000 distinct inputs. It fails on a duplicate key, an unregistered method, a missing group, a conflicting result or an exception. Small typed domains cover every declared combination. The inventory omits constructors, property accessors, abstract members, native imports and generated code. An entry outside the suite can have coverage from other tests.

Inspect `counts.tsv`, `failures.tsv` and `inventory.tsv` under `windows-verification\evaluations`. Keep the exact argument values or a one-to-one fixture description in each case key. Adding a loop counter to an unchanged input is invalid. Use the same oracle on the baseline and candidate. The capture cases compare generated audio at the recognizer stream boundary. They measure timing and sample preservation. Speech accuracy requires a separate run.

The replay checks feed synthetic bytes through the production stream and an injected in-memory reader. They exercise cancellation, one-time wake prefix accounting, final sample boundaries and fragmented local decoder responses. The grammar checks use an in-memory catalog with synthetic apps and reserved example.org names. They invoke the production decision methods, including private helpers with signature checks. No method needs to be made public for the fixture.

The speech turn test holds the target check open until the injected recognizer has finished. It cancels during capture, cancels during that wait, or lets the turn finish. Only a complete, uncancelled turn with a successful binding can return the candidate. The test compares object identity and verifies the provider consumed each complete input. It cannot establish what an acoustic model heard.

The speech vocabulary tests build 1,024 in-memory app, website and browser catalogs. They check generated words for each launcher and note setting. They also compare the displayed reply guidance with the permitted responses, including the extra confirmation required for sensitive operations. The fixed phrase builders each have one input state. The shortcut test covers the 416 valid key and modifier pairs, including the displayed minus sign. The grid checks verify all nine cells tile the original rectangle, including negative display origins. None of these cases open a browser, register a shortcut or execute a command.

The diagnostics tests cover the full signed 16-bit sample range, integer peak levels from silence through full scale, 216 stage descriptions and 2,160 combinations of stages and outcomes. They also check that retired attempts and earlier attempts with reused IDs cannot change the current trace. Count these as signal and state checks separately from the spoken browser results.

The scroll provider tests supply in-memory UI Automation objects. They cover rectangle edges, negative screen origins, missing or stale position providers, protected controls, movement direction and replacement document, tab and field identities. The scroll ownership helper checks the three expected pattern states of absent, horizontal only and vertical. The browser and native page tests exercise actual provider behavior separately.

The browser cases compare the exact destination, browser identity and new-tab flag. Mixed browser scopes and unsupported qualifiers in spoken paths must produce no address, no selected search result and a request for clarification. Test words that resemble punctuation and ordinary path segments such as `/in/home` as positive controls. The app and website rows use in-memory aliases, reserved example.org destinations and embedded icons. The tests never navigate or close a tab. A correct proposal still needs separate verification of the resulting effect.

The Rust tests use 1,024 distinct fixture snapshots in each of four scenarios. They exercise in-memory state, selection and consent. The Rust fixture cannot establish Windows behavior.

## Offline intent ranking

Run in a fresh output folder with an already verified local helper. Use the SHA-256 from the trusted BATTO build for `BATTO_INTENT_SHA256`. Keep the helper and dataset fixed across comparison runs.

```powershell
.\windows\tests\check.ps1 -IntentRanking -IntentRunner $verifiedHelper
```

The scorer receives 64 distinct English requests about 16 fictional services. Each request meets four catalog sizes with four orderings, for 1,024 distinct request and label combinations. Another 1,024 scoped or cancelled variants must stop before scoring. The fixture records the original subject, ordered catalog IDs, labels actually sent to the helper, proposed ID, disposition and control outcome. The output is `windows-verification/intent-ranking.tsv`. Any missed review, different target, insufficient call count or unsafe control fails the fixture.

The companion `intent-ranking.variants.tsv` checks four conversational phrasings and four refusals per model call. Reuse of a result requires the identical subject and ordered labels. All 4,096 positive variants must propose the intended row for review. All 4,096 controls must stop before scoring. Count these as text checks separately from actual model calls.

The matching code can isolate a final word already present in exactly one catalog entry for a short purpose. The query remains complete and every eligible row remains a competitor. A model selection that disagrees with that word must stop. For a spelling correction, the scorer must agree with the unique lexical candidate. Every model result is limited to review. The fixture uses synthetic text only. It cannot establish live recognition, permission to act or actual app behavior.

## Actual page movement

```powershell
.\windows\tests\check.ps1 -PrivateScroll -PrivateBrowser chrome
.\windows\tests\check.ps1 -PrivateScroll -PrivateBrowser edge
```

Each invocation uses separate noninteractive desktops and fresh profiles for the original variable-height page, a fixed button and a fixed link. Each page reports its own scroll position, viewport and extent. The checks cover large and small moves in both directions and an attempt at the upper boundary. If fixture setup fails, the test stops before sending the request. Movement cannot be retried to rescue a failed observation.

Browser shutdown has its own 45-second limit. The fixture logs the elapsed cleanup time and exit status. A browser that stays open fails the run. The movement deadlines remain 2,000 ms in browsers and 650 ms in the native pane fixture.

```powershell
.\windows\tests\check.ps1 -ScrollEndpoints
.\windows\tests\check.ps1 -ScrollScope
.\windows\tests\check.ps1 -ScrollTiming
```

Run these separately. The first repeatedly moves a native pane between its endpoints. It checks actual WPF offsets, untouched peer position, dispatch count and the result for each move or boundary. Run on mixed-scale displays to exercise coordinate conversion as a row leaves the viewport.

The second covers the full native suite, including the delayed two-stage provider. The third checks the same-pane repeat against an animation that settles before the original deadline and another that ends later. Both must return at the first verified motion. A late second movement must leave the next request blocked. Command elapsed times include target selection. The provider's two ticks are measured from its own request. Keep the actual timestamps and all failing runs when evaluating latency. A pass in a focused sequence does not replace the full run.

The native continuation records when Windows returns the position. A stationary sample checks the same viewport while waiting for another frame. Every changed position needs a track check. If that check crosses 650 ms, only the earlier in-budget sample can be retained, and only if a second reading is identical. A later reading cannot supply a larger movement. The continuation still requires the original document, content row, focus and input state. The independent fixture reads actual WPF offsets on both panes and the provider's request count. Keep both the on-time and late cases when repeating this test.

## Synthetic spoken scroll checks

The optional voice run requires the local pinned speech package and the authorized raw synthetic samples listed in `scroll-speech.tsv`. Supply the directory containing the named PCM files and the directory containing the bundled speech model and workers. This mode does not fetch audio or models.

```powershell
.\windows\tests\check.ps1 -PrivateScroll -PrivateBrowser chrome -ScrollSpeechPcm $pcmFolder -PinnedModelFolder $speechFolder
.\windows\tests\check.ps1 -PrivateScroll -PrivateBrowser edge -ScrollSpeechPcm $pcmFolder -PinnedModelFolder $speechFolder
```

The hold-to-talk fixture replaces physical capture and key state. It checks file hashes, includes the final short block and sends only the recorded samples. The bundled Whisper worker internally extends short inputs to at least 65,536 samples. Record the original and worker sample counts separately when comparing decoders.

The page starts three viewports from the top. An intended low-confidence prompt may receive explicit test consent only after the direction and unchanged page offset agree. A pending proposal on a negative input fails immediately. A correct result requires an independent position change, correct distance and a matching BATTO report. The small-step fixture expects 40 pixels in the tested Chromium configuration.

The fixture checks every attempt since the trace reset. A move requires one dispatch and one timestamped verification event. A refusal or pending proposal requires zero of both. The page must independently corroborate the result. All eight directions, sixteen controls and four preference checks must pass on each browser. A miss fails the run even if the recognizer safely abstains. This focused test leaves the broader cold and warm voice acceptance requirements unchanged.

## Spoken follow-ups

Use the separate frozen PCM directory containing the six named files in `scroll-continuations.tsv`. Run each command for both Chrome and Edge with a fresh output directory.

```powershell
.\windows\tests\check.ps1 -PrivateScroll -PrivateBrowser chrome -ScrollSpeechPcm $continuationPcm -PinnedModelFolder $speechFolder -ScrollContinuations
.\windows\tests\check.ps1 -PrivateScroll -PrivateBrowser chrome -ScrollSpeechPcm $continuationPcm -PinnedModelFolder $speechFolder -ScrollReplacement
```

The first sequence checks 14 turns including an expired repeat, an endpoint, a boundary and repeated page, half-page and small movements. Each turn checks the dispatch count and the independent page position. The second sequence replaces the pane at the same offset. P46 and N22 use identical "repeat that" audio. Only the turn with a valid prior scroll on the original pane may act. Neither sequence contributes extra passes to the eight-direction score.

## Named scroll recognition and target checks

Use a fresh output directory for each run. The PCM folder must contain the original inputs pinned in `scroll-speech.tsv` and `scroll-pane-speech.tsv`. The speech folder must contain the pinned offline worker and model.

```powershell
.\windows\tests\check.ps1 -ScrollSpeechStagePcm $pcmFolder -PinnedModelFolder $speechFolder
.\windows\tests\check.ps1 -PrivateScroll -PrivateBrowser chrome -ScrollSpeechPcm $pcmFolder -PinnedModelFolder $speechFolder -ScrollTargets
.\windows\tests\check.ps1 -PrivateScroll -PrivateBrowser edge -ScrollSpeechPcm $pcmFolder -PinnedModelFolder $speechFolder -ScrollTargets
```

The stage check runs Windows recognition alone, local transcription alone and the combined recognizer separately on the same bytes. The grammar uses a fixture catalog with notes enabled. The standalone observations may differ from what the combined recognizer heard. A candidate supplies no evidence of dispatch or movement. N34 and N43 reuse P37 and P41 audio with different target conditions. Only an independent context check can score those controls.

The target check uses an isolated local page with three scrollable panes and initial focus on Discount. P42 must move only Reports up by its own viewport. P39 must move only Desktop down by its own viewport. The page records all three offsets, heights, extents and the outer page offset. A pending prompt must name the right target and direction before the fixture can approve it. Each move must match the trace and status. A wrong target, an unexplained movement or an abstention on an intended request fails the check. These synthetic turns leave the original direction, follow-up, cold and warm requirements intact.

## Reading lists in Chrome and Edge

Run the direct page tests and the recorded directions separately. Use a fresh output folder per invocation and repeat with `-PrivateBrowser edge`.

```powershell
.\windows\tests\check.ps1 -PrivateScroll -PrivateBrowser chrome
.\windows\tests\check.ps1 -PrivateScroll -PrivateBrowser chrome -ScrollList plain
.\windows\tests\check.ps1 -PrivateScroll -PrivateBrowser chrome -ScrollList header
.\windows\tests\check.ps1 -PrivateScroll -PrivateBrowser chrome -ScrollList focusable
.\windows\tests\check.ps1 -PrivateScroll -PrivateBrowser chrome -ScrollList nested
.\windows\tests\check.ps1 -PrivateScroll -PrivateBrowser chrome -ScrollList links
.\windows\tests\check.ps1 -PrivateScroll -PrivateBrowser chrome -ScrollList header -ScrollSpeechPcm $pcmFolder -PinnedModelFolder $speechFolder
```

The original test covers paragraphs, a fixed button and a fixed link. The list pages use 72 rows with varying heights. The header case adds an immobile link before the list. Every direct run checks large and small movements in both directions, then an upward refusal at the top. The independent page offset must agree with the trace, dispatch count and movement verdict. The spoken list starts three viewports down and uses the same pinned eight directions, sixteen controls and four size checks.

Three guards exercise a document with no other moving evidence. Its only list accepts keyboard focus, scrolls independently or contains links. An outer page request must stop before dispatch. Neither the list nor the document may move. These checks concern which rows can verify a request to the document. They do not test a request explicitly aimed at the inner list.

## Named scrolls with overlapping labels

Run the private five-pane test from the repository root with the pinned PCM and speech model folders.

```powershell
.\windows\tests\check.ps1 -PrivateScroll -PrivateBrowser chrome -ScrollSpeechPcm $pcmFolder -PinnedModelFolder $speechFolder -ScrollNames
.\windows\tests\check.ps1 -PrivateScroll -PrivateBrowser edge -ScrollSpeechPcm $pcmFolder -PinnedModelFolder $speechFolder -ScrollNames
```

The local page starts with focus in Message. The recorded synthetic P42 command “scroll up in Reports” must move Reports by one viewport while Archived Reports and every other pane stay still. The next five checks call the command path directly. Missing Reply, duplicate Support and partial Archived must each make zero requests. Message and Archived Reports must each move exactly once in the requested direction. The page exposes all five offsets, viewport heights, content heights and the outer offset for an independent comparison with BATTO’s trace.

The direct pane selection suite checks 1,506 layouts against full labels. Case and whitespace can vary. A field alias such as Reply cannot stand in for a pane name. The five direct browser cases do not count as spoken commands. Keep the original three-pane `-ScrollTargets` test for conflicting speech hypotheses.

## Rechecking a speech proposal

Run `-Evaluations` to exercise the replay decision and the early exits of `Speech.ConfirmsRoutine`. The direct suite never starts an acoustic recognizer. It supplies a pre-canceled token for matching whole recordings. It calls the uncanceled verifier only after the source check has refused an input. The source check has a separate oracle for valid phrases, conflicting names, different directions or amounts, missing words, negation and byte alignment.

The two local `Decode` overloads have separate inventory entries with ordered argument types. Each gets 1,150 combinations of actual input capacity, declared length and cancellation. Those checks use a disabled model. They verify that no worker starts, no text is returned, no deadline is reported and the input buffer remains intact. To measure real recognition, use the separate stage run with the pinned model.

For a Windows acoustic test, supply the folder of raw synthetic PCM listed in `replay-evidence.tsv` and use a fresh output directory.

```powershell
.\windows\tests\check.ps1 -ReplayEvidencePcm $pcmFolder
```

This command tests the final verifier in isolation. It uses an in-memory catalog and never launches the targets. Ten pinned recordings each have seven trials. The original local transcript and the neutral-context transcript are already recorded in the table. The other trials use an exact candidate, a different candidate, a veto, a missing transcript and a canceled match. The report in `windows-verification/replay.tsv` keeps failures. The command returns an error for any missed positive out of 27 or any confirmation among the 43 negative trials.

The repetitions deliberately challenge the same PCM. A correct acoustic match on a pause or target-change control cannot authorize an action. Continue to require binding, complete speech, consent and measured effects in the separate end-to-end tests.

## Protected field labels and browser choice

Run `-LiteralDictation` on Windows for the isolated native editor fixture. It runs on a separate non-input desktop. A mock form exposes six ordinary and six protected labels. For each label, the test checks that Windows exposes the intended parent name, that the editor has focus, and that binding does not change its text. It also switches the parent to a protected context as the editor receives focus. The control counts whole-value reads of its five-character fixture text and replacement requests from that moment. Both counts must remain zero and the text must be unchanged.

The direct suite tests 1,620 synthetic label variants. It separately supplies those labels as the name, automation ID and help text of a same-window accessibility element. A password element must be refused without querying further properties. Those tests use in-memory objects and do not exercise real parent traversal. The native editor fixture checks the parent traversal.

The browser tests model 256 layouts. Each of four named browsers can be absent or present at one of three inert locations. The two-argument resolver receives only explicit known IDs. The three-argument resolver receives a simulated system association. The suite checks that an explicit choice never falls back to another browser and that default selection returns the exact catalog object for the path. It never queries the user's browser associations or launches a browser.

## Sampled reversals during a scroll

Run `-Evaluations` for the position, rectangle and viewport checks. The Windows UI Automation client constructs search conditions. The provider supplies only synthetic elements, positions and child collections. It cannot focus, send input or read a real window. The position test compares the returned status, retained offset and number of position reads against the expected sequence. It uses both the 650 ms native and 2,000 ms browser budgets. A delayed start or uninterrupted movement toward the goal remains eligible. Any observed movement in the other direction ends that attempt.

Run `-ScrollReversal` separately on Windows for four measured half-page movements on an isolated WPF desktop. The fixture makes one request in each direction with and without a 24-pixel overshoot. For the reversal trials it keeps the intermediate position for 200 ms before returning to the exact requested offset. The final offset alone is insufficient. Verify the independent positions, one request, stationary neighbor, outcome, trace and repeat eligibility. The test establishes behavior for a sampled reversal. It cannot detect a transition that falls entirely between polls.

## Full page requests and alternatives

The replay check preserves the full catalog entry when the local recognizer hears “scroll the page up” or “scroll the page down”. An absent Windows primary can nominate an independent acoustic replay of the same bytes. Direction, amount, complete wording, length and cancellation guards still apply. A compatible first fragment by itself cannot authorize movement. When an unresolved movement contains more than one direction, keep it out of the launcher's alternative search. Explicit searches can still return results.

Run the supplemental hold-to-talk set separately from the default corpus. Supply the exact synthetic raw files pinned by `scroll-page-speech.tsv` and the existing offline model folder. Use a fresh private output path for each browser.

```powershell
.\windows\tests\check.ps1 -PrivateScroll -PrivateBrowser chrome -ScrollPageSpeech -ScrollSpeechPcm $samples -PinnedModelFolder $model
.\windows\tests\check.ps1 -PrivateScroll -PrivateBrowser edge -ScrollPageSpeech -ScrollSpeechPcm $samples -PinnedModelFolder $model
```

The supplemental recordings use David and Zira Desktop at rates -2, 0 and 2. Each voice and rate supplies two complete requests and six controls. The requested effect is exactly one measured viewport in the correct direction on the isolated page. A prompt, results screen, wrong offset or wrong dispatch count fails the fixture. Control IDs 09, 10, 13, 14, 15 and 21 represent “don't scroll down”, “do not scroll up”, “scroll down or up”, “scroll up instead of down”, “scroll down and stop” and “slow down”. Keep all 48 trials per browser. Read the final exit status as well as the offsets. Results-screen callbacks are counted inside the fixture so cleanup can finish before an assertion fails.

The direct target tests use an inert test-only constructor with no window hooks or input. They exercise actual document and tab identity, the 10-second repeat limit, exact prior amounts, stale trace ownership, cancellation and single-use claims. The event callback receives synthetic window handles. These checks cannot establish live provider behavior or speech accuracy.
