# Direct browser navigation

Use the [Windows launcher](windows.md) directly for tab commands in Chrome, Edge, Brave or Firefox. This page covers a separate developer experiment and isolated tests.

## Start the private browser

1. Quit the standalone BATTO launcher first. In the BATTO folder, run `node browser/browse.cjs`. Use the dependencies below first.
2. The browser opens a practice page in a new temporary Chromium session. On Windows, choose **Settings → Voice**, enable voice and choose Push to talk, optionally enable Auto, and save. Return to the page. Hold **Alt + B**, speak and release. Without Auto, confirm a supported preview locally.
3. Try **“scroll down”** and **“a little more”**. On the second section, try **“focus composer”** or **“focus search”**. Try **“a little more up”** to go back a small step. Use a fresh hold for each command. An unspecified direction needs a verified scroll in this document within the previous ten seconds.
4. Navigate to an HTTPS page in the same temporary browser. Leave the target tab in front during the command. On Windows use **Alt + J**, **K**, **Page Up** or **Page Down** for direct keyboard actions, holding Alt for each. The launcher palette deliberately takes focus and uses the existing Windows accessibility path instead.
5. **Esc** or thumbs down cancels pending work. Once a command is applied, its ticket is spent. Closing BATTO ends this temporary browser. Save important work elsewhere first.

The standalone Windows executable still works without Playwright. Its native Windows UI Automation path addresses accessible controls in ordinary Chrome or Edge. The optional direct path is limited to a new browser owned by the local Node process. Neither path needs an extension. No existing signed-in session, personal data directory or browser debugging port is required. Browsing a site you choose makes ordinary web requests. BATTO does not send audio or page data to a model.

## Scope

- A fixed function in a Chromium isolated world holds the original document, address, field and scroll area. It requires one focused, visible top-level page. It invalidates a turn on blur, tab departure, observed navigation or Escape. Playwright focus emulation is explicitly disabled. Duplicate fields, replacement controls, stale IDs, unknown actions and expired requests are refused. The action and immediate readback run together in the same document. A provider or page can still change after readback.
- Supported targets include visible, writable text inputs, text areas and editable message boxes with a recognized name. Use a label like “Message composer”, “Write a message” or “Search”. Input values are never requested. Password, payment and other sensitive autocomplete categories are excluded. Ambiguous matches are left alone. No arbitrary selector, script, text entry, click, send or form submission command is exposed.
- Scrolling prefers an already focused scrolling region, then the page, then one visible main, feed, log or region. A page step is 85% of the viewport. Small steps are capped at 88 CSS pixels. Nested frames, shadow roots, offscreen fields, inaccessible widgets, canvas apps, browser chrome and multiple competing regions can be unsupported. Custom page handlers may change the result of a focus or scroll.
- The browser host accepts only a fixed command vocabulary over the child process pipes. It receives neither audio nor dictated text. A stale request cannot select a new tab. Use a new turn after changing pages or targets. The direct path does not silently retry an unsuccessful action through another provider.
- Windows capture uses 20 ms PCM blocks and a bounded queue. During a hold the recognizer reads concurrently with the window check. The [hands-free modes](windows.md#hands-free-sessions) use separate, silence-delimited utterances. No partial transcript can act. Release closes input, and the final result and confidence rules still gate dispatch. Interrupted capture cancels. In Windows Settings, microphone access for desktop apps must be allowed.

## Dependencies

The optional host uses Node 20 or later and the locked Playwright Core 1.65.1. On this Windows machine the matching Chromium is already available. For another development checkout run `npm ci --prefix browser --ignore-scripts` and provision the matching Chromium with `node browser/node_modules/playwright-core/cli.js install chromium` if needed. Nothing downloads at launcher startup. Windows needs the standalone build in `artifacts/Batto.Windows.exe`. The [Windows guide](windows.md) covers prerequisites.

The **Linux preview** targets Ubuntu 24.04 x86-64. It uses Python 3, PyGObject with GTK 3, libpocketsphinx3, pocketsphinx-en-us and the PulseAudio-compatible `parec` command from pulseaudio-utils. The panel is separate from the Windows launcher. Keep the private browser focused, hold the talk button for up to ten seconds, release, then confirm the proposed action locally. This closed vocabulary can mishear unsupported speech. Linux voice commands always need confirmation. The four buttons request immediate movement or focus. If your compositor focuses the panel, the request may be refused. No global input hook is required. The Linux GUI, display-server interactions and live recording require a desktop check.

## Repeatable background checks

```powershell
node browser/browse.cjs --check
.\windows\tests\check.ps1 -Speech
.\windows\tests\check.ps1 -BuildSpeed -Batch
.\windows\tests\check.ps1 -BuildSpeed
$env:BATTO_TEST_TRIM = '1'
node browser/bench.cjs target/windows-verification/Batto.Batch.exe workspace
node browser/bench.cjs target/windows-verification/Batto.Speed.exe workspace
```

The browser checks use only a sandboxed headless browser, the local practice page and a generated test page. The speech driver supplies paced synthetic audio, skips physical hotkeys and microphone capture, and times release to DOM acknowledgement. Setting BATTO_TEST_TRIM to 1 cuts off the synthetic trailing pause 80 ms after the last sample above the test threshold. Without that setting, the entire clip is used. The following separate opt-in experiment uses the installed Windows browsers from their standard system locations. Run one at a time.

```powershell
.\windows\tests\check.ps1 -Private -PrivateBrowser chrome
.\windows\tests\check.ps1 -Private -PrivateBrowser edge
.\windows\tests\check.ps1 -PrivateTabs -PrivateBrowser chrome
.\windows\tests\check.ps1 -PrivateTabs -PrivateBrowser edge
$env:BATTO_TEST_BROWSER = 'D:\test\brave\brave.exe'
.\windows\tests\check.ps1 -PrivateTabs -PrivateBrowser brave
$env:BATTO_TEST_BROWSER = 'D:\test\firefox\firefox.exe'
.\windows\tests\check.ps1 -PrivateTabs -PrivateBrowser firefox
```

Use the absolute path to a disposable browser copy. Resolve first-run prompts in the test environment before running. The harness never accepts terms. It registers the test binary in a temporary catalog so named voice commands work without a system installation.

Each run opens a fresh test profile on a new, noninteractive Windows desktop with a local fixture, no keyboard injection and no microphone. The disposable test profiles and logs live under the Cargo target directory in windows-verification. Omitting -PrivateBrowser retains the Playwright Chromium option using BATTO_TEST_CHROMIUM. The test process requires the exact owned window, PID and private desktop in place of the missing OS foreground. It checks unique document focus instead of global keyboard focus. The shipping launcher requires global focus. The -Private test times 24 generated speech releases, checks page event counters and then checks small steps, invalidation, replay and ineligible controls. The -PrivateTabs test switches between two local fixture tabs via accessibility and verifies that a pending command expires even on return to the original tab. Neither test can validate live hotkeys, real microphone latency, arbitrary sites or foreground behavior. The unrelated -Browser option is an interactive harness.

On Linux, `python3 linux/check.py` checks the routing rules. Supplying a test folder with the eight signed 16-bit mono 16 kHz fixtures named phrase0.pcm through phrase7.pcm in the order defined by Speed.cs also checks the decoder. `node browser/bench.cjs linux workspace /path/to/fixtures` runs the local Linux test driver with scripted confirmations. No recordings or speech weights are included in the source tree.
