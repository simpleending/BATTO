# BATTO

A local voice and keyboard launcher for Windows x64. Ask BATTO to open an installed app by name, or hold a shortcut and speak a command. Keyboard search still works with the microphone off.

[Download the Windows ZIP](https://github.com/simpleending/batto/releases/latest/download/BATTO-Windows-x64.zip) · [Visit the website](https://trybatto.vercel.app/) · [Windows guide](docs/windows.md) · [License](LICENSE)

[New in v0.3.8.11](https://github.com/simpleending/batto/releases/tag/v0.3.8.11) — Ask for a full or half page, specify a website or app by name, or say “place my caret in the reply field.” BATTO asks before using a newly recognized phrasing and leaves uncertain launch matches for you to choose.

![BATTO launcher with app, site and browser actions](docs/launcher.png)

## Start in a minute

The Windows ZIP includes Potion, Needle and Whisper base.en. BATTO checks Potion in the background as the launcher opens. There is no separate model download. Choose **Settings → Voice → Models** to test either model or turn it off. Open **Practice commands** for an offline walkthrough. [Guided control](docs/guided-control.md) covers numbered choices, the grid, corrections, drafts and site shortcuts.

1. Extract the **whole ZIP** to a local folder. Open **Batto.Windows.exe**. The portable build is unsigned. Keep Windows protections enabled and check the release checksum before using it.
2. Press **Ctrl + Space** to toggle the launcher. Search for an app, site or action, then use ↑, ↓ and Enter. Try `24 * (3 + 2)` to calculate, or **Ctrl + K** to set an alias.
3. For voice, open **Settings → Voice** and choose **Test microphone**. Enable voice and save. The v0.3.8.11 ZIP includes **Whisper base.en** for supported short English commands. It runs on your CPU without a download, API key or cloud transcription. ZIPs without that folder use the installed US English Windows Speech recognizer. Windows Speech also handles broader commands and dictation. Windows microphone permission is required only for voice; keyboard control works without it. See [offline voice capabilities and limits](windows/offline-speech/BUILDING.md).
4. For hands-free control, choose **Always listening**, enable **Auto**, then **Save and listen**. Say “open a new tab in Chrome” or “open Antigravity” if installed. To browse the list, say “open launcher”, wait for the panel, then name an app or site. Nearby speech can trigger commands. Stop with **Esc** or the tray menu. BATTO starts with the microphone off each time. Use **Alt + L** to resume the saved mode.
5. For push to talk instead, return to a Chrome or Edge tab. Hold **Alt + B**, say “focus search” and release. For a confirmation, hold the displayed shortcut again, say the exact answer on the bar, then release. To approve without speaking, use the confirm button or **Alt + Y** if shown. **Esc** cancels. Try “focus composer” on a page with one visible message box.

![BATTO voice approval in light mode](docs/light.png)
![BATTO voice approval in dark mode](docs/dark.png)

## Startup updates in source builds

The v0.3.8.11 ZIP predates this setting. In a build with **Settings → Updates**, choose **Check now** for a one-time check or turn on **Update automatically on launch**. Both are optional. Automatic updates are off by default.

BATTO contacts GitHub for the latest stable Windows x64 release. It checks GitHub’s SHA-256 digests for the ZIP and manifest, then checks every packaged file. The releases are unsigned. These checks depend on GitHub and the release publisher. Voice recordings, commands and page content stay out of update requests.

Updates download in the background and take effect the next time you open BATTO. Keep using your original shortcut. BATTO stores the new copy under `%LOCALAPPDATA%\BATTO\WindowsUpdates` and leaves the original folder intact. **Use original on next launch** turns off automatic updates and clears the redirect. To bypass updates for one launch, run the original `Batto.Windows.exe --no-update`.

## Make it yours

| I want to… | What to do |
| --- | --- |
| Open an app | Say “open Chrome”, “launch Chrome” or “open Notepad”. BATTO must recognize the installed app. |
| Choose the browser | Say “open GitHub in Chrome” or “open Reddit in a new Edge tab”. A named browser overrides your saved preference for that request. |
| Switch tabs | With Chrome, Edge, Firefox or Brave in front, say “next tab”, “go back a tab”, “go to the second tab” or “switch to the GitHub tab”. Say “show tabs” if more than one matches. |
| Close a tab | In Auto, say “close this tab” to close the currently selected browser tab. In Ask mode, check the tab and say “yes” or “close it”. BATTO keeps the last tab open and leaves the browser’s unsaved-changes warning alone. |
| Choose a website | Say “open a website”. With the launcher in front and Always listening on, say “GitHub”. |
| Visit a subreddit | Say “open the Python subreddit”, “open Reddit programming” or “open R slash Linux”. Try “open subreddit spelled R U S T” for tricky names. |
| Open a specific page | Say “open example dot com slash about” or paste a full HTTPS link in the launcher. Check the destination. Say “confirm open link” only if the voice bar asks for it, or choose Confirm. Say “no” to cancel. |
| Find a page by topic | Say “search the web for red pandas”. Approve to open the search on Google. |
| Open a site | Say “open Git Hub”, “open pull requests” or “open the Codex Reddit”. The launcher understands the same phrases. |
| Move a window | Say “move this window left”, “snap window right” or “restore window” over a resizable, non-maximized window. |
| Focus a field | Try “jump to the search field” or “put the cursor in the reply box”. The field must have a unique, accessible label. |
| Mark the screen | Point at something and say “circle here”, “point here” or “underline here”. Hold the talk shortcut and say “write on screen hello world” to show a temporary note. **Esc** clears it. |
| Switch views | Double-click the pill or floating icon to expand it. Choose **Collapse to floating pill** beside Minimize to go back. The mic stays in its current state. |
| Resize BATTO | Drag the right grip on the pill or lower-right grip on the launcher. Try “make the pill bigger” or “make the launcher smaller”. Double-click the grip to reset. |
| Use one key | Click the shortcut in Voice, press F8, then save. Shortcuts also accepts Ctrl, Alt or Shift plus one key. |
| Skip routine prompts | Enable **Auto** once for clear scroll, focus, window positioning and named app or site requests. Corrections and model suggestions still ask. |
| Use a wake word | Choose **Wake word**, enter a phrase and select **Save and listen**. Try “hello atlas scroll down”. |
| Listen continuously | Choose **Always listening** and start explicitly. With Auto enabled, nearby voices can open known apps and sites. Ambient single-word directions and window moves still ask. |
| Dictate | Hold **Alt + N** or say “type” followed by your text. Review the recognized words and copy them. Verified classic Windows Edit fields can also offer **Insert**. |
| Navigate by keyboard | **Alt + J** focuses the composer, **Alt + K** focuses search and **Alt + Page Up / Down** scrolls. |
| Change the theme | Choose System, Light or Dark in **Settings → Voice → Appearance** for the launcher, voice bar and screen notes. The translucent glass uses a local light field and leaves the desktop visible around the rounded corners. |

Voice and copy history start off. New profiles select Auto for clear routine commands once voice is enabled; you can turn Auto off. BATTO never starts a listening session at launch. **Alt + L** toggles a saved hands-free mode. **Esc** or the tray's **Stop** ends it. Use **Quit** in the tray to exit.

## What runs locally

The Windows app uses WPF and Windows UI Automation. The optional bundled recognizer only handles short English commands, not dictation or arbitrary apps. On a slower CPU, especially without AVX2, use the on-screen confirmation if the ten-second prompt would expire. BATTO does not keep recordings or a transcript log; copying a draft is a separate user action. No extension, sign-in, server or API key is required. The launcher recognizes installed apps and built-in web shortcuts. You can also open [other subreddits and HTTPS pages](docs/windows.md#open-apps-and-websites-by-voice) after reviewing the address. It cannot run arbitrary shell commands or send messages. Missing or ambiguous browser fields, inaccessible pages, and tab changes can prevent an action. Keep the intended tab in front.

Common commands like **scroll down** run without an AI lookup. With the local model bundle, hold **Alt + B** and describe a control in the active window, or press **Enter** on an unmatched launcher query. “Get me the weekly report” can find a button named **Weekly reports**. Confirm to focus it. You choose whether to press it.

The [optional models](docs/models.md) run locally. Remove the `Intent` folder to turn off semantic matching or the `Needle` folder to turn off navigation suggestions. Older downloads may only include Needle.

Preferences, aliases and snippets use Windows per-user protection. Copy history holds only recent copies made through BATTO in memory. It does not monitor your clipboard. See [privacy and browser limits](docs/windows.md#keyboard-and-privacy).

## Build and test

Use x64 Windows, Rust with the MSVC toolchain, Visual Studio C++ Build Tools, the Windows SDK with x64 resource compiler and the .NET Framework 4.8 SDK with x64 TlbImp. From the repository root, build the core app without any model downloads.

```powershell
cargo run --locked --offline -- app
```

```powershell
cargo test --locked --offline --tests
cargo clippy --locked --offline --all-targets -- -D warnings
.\windows\tests\check.ps1
.\windows\tests\check.ps1 -Speech
.\windows\tests\check.ps1 -Model
.\windows\tests\check.ps1 -Flow
```

For the release package with the local model, use Zig 0.16.0 and PowerShell 7. The explicit pack command downloads pinned Potion and Cactus files on the first run and verifies their hashes. Use a fresh output folder.

```powershell
.\model\pack.ps1 -Output .\target\package
.\model\test.ps1 .\target\package
```

The [isolated browser tests and Linux experiment](docs/navigation.md) are separate from the Windows release. The [Rust command fixture](docs/architecture.md) exercises routing independently. The [landing page](landing/README.md) shows the Windows interface in one short, silent film.

## Contributing

Include steps to reproduce the problem and a focused test. Use synthetic examples, keep microphone and browser tests opt-in, and leave personal recordings, profiles, keys and compiled models out of commits. For browser changes, check that changing tabs cancels a pending command.

BATTO code is available under the [MIT license](LICENSE). Models, third-party tools and brand marks have [separate notices](THIRD_PARTY.md).
