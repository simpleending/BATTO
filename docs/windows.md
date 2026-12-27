# BATTO for Windows

Extract the entire [release ZIP](https://github.com/simpleending/batto/releases/latest/download/BATTO-Windows-x64.zip). Keep the **Intent** and **Needle** folders beside **Batto.Windows.exe**. If your ZIP also includes **Speech**, keep it there too. The bundled recognizer needs a normal folder on an internal drive; it does not run from a removable drive, network path or linked folder. Both models are included and enabled by default. BATTO checks Potion with a fixed example after the launcher appears. You can start typing immediately. The microphone stays off.

## The voice bar

Drag the bar or the floating icon to move it. Click the crest to shrink the bar, then click the icon to expand it. Double-click either size to expand into the launcher. Choose **Collapse to floating pill** beside Minimize to return to the same place. This keeps your current microphone setting, including **Mic off**. Turning off animations in Windows makes the change instant.

Minimize hides the launcher in the tray. If you’re listening, the bar stays visible so you can see the mic state and stop it. A confirmation can expand the bar to show the full request. Right-click the floating icon, press **Esc**, or choose **Stop** in the tray to end listening. After restarting BATTO, **Alt + L** resumes the saved hands-free mode.

With Auto enabled, try **“open a new tab in Chrome”**, **“new tab in Chrome”**, or **“open a new tab in Edge”**. If BATTO only caught a faint **“new tab”**, it may ask you to confirm. In the named browser BATTO checks the original window and tab and invokes the browser’s own accessible New tab button. An unavailable or ambiguous tab strip stops the request. From a different application BATTO asks the installed browser to open `about:blank`. It never types a shortcut into another window. The browser decides which window receives that page.

Say **“open Antigravity”** or **“open Visual Studio Code”** for installations in the standard user or system program folders. Open the launcher to check which apps BATTO found. Windows Speech can miss short phrases. If “new tab” is missed, try the full request with the browser name.

## Browse by voice or keyboard

| Request | Result |
| --- | --- |
| “Open GitHub in Chrome” | Open the known site in Chrome for this request. |
| “Open Reddit in a new Edge tab” | Send the Reddit homepage to Edge. |
| “Open example dot com in Edge” | Show the full address and requested browser for approval. |
| “Next tab” or “previous tab” | Switch within the current native tab strip. |
| “Go to the second tab” or “switch to tab three” | Select a visible position. The first tab is number one. |
| “Switch to the GitHub tab” | Look for one matching tab title. If there are several, use “show tabs” and choose by number. |
| “Close this tab” | Close the selected native browser tab in Auto. When asked, check the tab and answer “yes”, “close it” or “no”. BATTO won't close the last tab. |

You can also type requests in the launcher. For a tab action, open the launcher from the browser with **Ctrl + Space** so BATTO can remember the original tab. **Auto** can act on a clear, unambiguous switch. A close always needs confirmation. Changing tabs while the prompt is open cancels it. BATTO leaves the last tab open and never dismisses a browser’s unsaved-work prompt.

Chrome, Edge, Firefox and Brave support native tab commands. Try “open a new tab in Firefox”, “move one tab to the right”, “go back a tab” or “close out this tab”. Closing requires confirmation even with Auto. BATTO keeps the final tab open. A switch or close request stays in the active browser window. A hidden, grouped or unsupported tab strip can prevent a command. If a named browser is unavailable, choose an installed one. For new sites, an explicit browser name takes priority over the preference in Settings.

## First run

On x64 Windows, open the standalone **Batto.Windows.exe** or build with `cargo run --locked --offline -- app` at the project root. The Rust build uses the installed .NET Framework 4.8 x64 C# compiler, WPF, System.Speech and Windows UI Automation. Building requires the Windows SDK x64 resource compiler and x64 TlbImp from the .NET Framework 4.8 SDK. The compiler embeds the native UI Automation interfaces, so the standalone app does not need the SDK or a sidecar DLL. It downloads nothing. Running the Rust program with no arguments on Windows also starts the launcher. Keep that wrapper with its original build tree. The standalone Windows executable contains its own resources.

1. **Ctrl + Space** opens the launcher from the current app. Use **Ctrl + ,** or the Settings button. If a shortcut is already in use, check the footer or open BATTO from the tray.
2. In Voice, use **Test microphone** for a three-second input-level check; capture stops when the check ends or you press **Esc**. Voice is off until you enable it. New profiles have **Auto** selected for clear, routine commands, not for always-on listening. Choose **Push to talk**, **Wake phrase** or **Always listening** separately and save. Existing Auto/Ask choices are kept. Windows desktop microphone access is required for voice. If the extracted package contains `Speech/ggml-base.en.bin`, the included Whisper base.en model runs short English commands locally on the CPU even without the Windows recognizer. Older ZIPs without that folder rely on Windows Speech. The fallback is not dictation or arbitrary app control. To disable it, clear **Use the included offline English speech model** and save. BATTO does not change system microphone settings.
3. In a supported tab, hold **Alt + B**. Speak as you press and release within 20 seconds. The local tab lookup runs concurrently with microphone startup. Device startup latency varies. The command button can also be held. Press **Esc** to cancel pending work.
4. Try “focus composer”, “focus search”, “scroll down”, “a little more up” or “open Notepad”. To continue the last successful scroll, hold again and say “a little more” within 10 seconds on the same document. “Again” requests a full page. A directionless follow-up needs a previously verified movement.
5. **Auto** opens a clearly named installed app or known website directly. Try **open a new YouTube tab in Chrome**. If the app or tab name is unclear, nothing is queued: repeat the full command. Say **close this tab** to request a close on the selected native browser tab; BATTO keeps the last tab open and never dismisses the browser's unsaved-changes warning. In Ask mode, a fresh tab-close question accepts **yes**, **close it** or **cancel**. New addresses still require **confirm open link**. In push-to-talk, hold the shown shortcut while answering, then release. **Esc** stops listening. A pending question expires after ten seconds or when the target changes.
6. Hold **Alt + N** for dictation, or say “type” or “dictate” followed by your draft. BATTO keeps the recognized words for review. Edit or copy your text, or choose **Insert** for a verified native Windows Edit field. BATTO checks the field and selection again before inserting. In a browser, copy the draft yourself. BATTO never presses Send.

Open **Settings → Voice → Practice commands** for a local exercise. See [Guided control](guided-control.md) for numbered hints, browser navigation, app vocabulary and draft corrections.

## Open apps and websites by voice

With **Always listening** running, say “open launcher”. Wait for the panel, then say the name of an installed catalog app or site, such as “Chrome” or “GitHub”. A name alone works while the launcher is in front. With another app in front, use a complete request such as “open Chrome”, “launch Chrome”, “open Google Chrome” or “go to YouTube”.

“Open a website” shows the Websites list without choosing a row. Try “open GitHub”, then “open pull requests”. With Auto enabled, clear requests for known destinations can open immediately. The launcher also accepts keyboard search.

For a new destination, say the request directly, add your wake phrase in Wake word mode, or type in the launcher and press Enter. Check the full address on the voice bar. Scroll through long links. Say **confirm open link** when prompted, or choose Confirm. **No** dismisses it. New addresses need approval even with Auto. Switching tabs while the question is open cancels it.

| Destination | Try saying | Keyboard example |
| --- | --- | --- |
| Reddit community | “Open the machine learning subreddit” or “open Reddit machine learning” | `r/MachineLearning` |
| Unfamiliar name | “Open subreddit spelled R U S T” | `r/rust` |
| Subdomain | “Open docs dot Python dot org” | `docs.python.org` |
| Specific page | “Open example dot com slash about” | `example.com/about` |
| A topic without a URL | “Search the web for red pandas” | `search the web for red pandas` |

Community names can contain letters, numbers and underscores. BATTO joins spoken words, so “Windows eleven” becomes `windows11`. Say “underscore” when needed. If speech gets a name wrong, dismiss it and spell it out or paste the link. BATTO builds the URL locally. It cannot tell whether a site or community exists before you visit.

Say “dot”, “slash”, “dash” or “question mark” for separators. Paste a complete HTTPS link for case-sensitive paths, queries or fragments, such as `https://example.com/Guide?page=Two#Setup`. The input and resulting link must each fit within 4,096 characters. International domain names appear in ASCII form. The app checks endings offline against the [IANA list](https://data.iana.org/TLD/tlds-alpha-by-domain.txt) bundled in `windows/tlds.txt` (version 2026121901). IP addresses, custom ports, embedded logins and non-HTTPS URLs are unsupported.

Use **search the web for** when you know the topic but not the address. The explicit search opens Google with the displayed query after approval. Ordinary launcher filtering stays local. Avoid private links, passwords or tokens. The browser can record destinations in its history.

## Answer aloud

While a question is visible, **no**, **nah** or **cancel** declines it. A clear **yes** can open the named app or close the selected tab; **confirm launch** and **close it** are alternatives for those two actions. For an unfamiliar link or other sensitive operation, follow the specific phrase on the bar. If a reply isn't understood, the same question stays visible until its original deadline. You can use the Confirm button or **Alt + Y** if shown. In push-to-talk, hold the shortcut again while answering. In hands-free mode, answer directly. Say **stop** or press **Esc** to end listening. Anyone nearby could answer a live prompt. With nothing pending, **yes** does nothing.

## Find a destination or move a window

You can ask “could you pull up my pull requests” or “please bring up Calculator”. For a smaller movement, try “can you scroll up a bit please”. Clear scroll requests go directly to navigation without a model. The local vocabulary covers familiar verbs and installed catalog entries. It does not interpret every sentence.

| Say or type | Result |
| --- | --- |
| “Open Git Hub” | GitHub home |
| “Open pull requests” or “show my pull requests” | [Your GitHub dashboard](https://github.com/pulls) across repositories |
| “Open Reddit Codex” or “open the Codex Reddit” | [r/codex](https://www.reddit.com/r/codex/) |
| “Close this pull request” | Proposes focusing the **Close pull request** button on the active GitHub conversation. You make the final choice on GitHub. |
| “Move this window left” or “snap window right” | Moves the original resizable, non-maximized window to half of its monitor |
| “Restore window” | Undoes the last move on that window |

With the browser preference set to **Current**, sites open in the original browser when BATTO recognizes its installed executable. From another app, BATTO chooses a supported browser from the catalog. Windows and the browser choose the profile and tab for new destinations. BATTO never passes a spoken URL to a shell.

“Close this pull request” only focuses GitHub’s button. Chrome or Edge must expose the current github.com pull request URL and exactly one enabled button with the expected English label. You complete that action on GitHub.

Try **jump to the search field**, **put the cursor in the reply box** or **scroll down** from a Windows app. Use the voice or direct keyboard shortcut while the app is active. Windows UI Automation must expose a single eligible field or scroll area. Tabbed apps, web views and custom controls may be unavailable. The launcher’s saved-tab shortcuts work in Chrome and Edge. Window moves with Auto can skip approval during push to talk or after a wake phrase. Continuous listening still asks.

## Write on the screen

Open **Settings → Voice → Screen writing** to check whether Windows can recognize English dictation. Enable voice and screen writing, then save. Screen writing is on by default for existing users. Turning it off leaves circles, arrows and underlines available.

If English recognition is missing, select **Download English speech**. Review the prompt and choose **Download and install**. Windows requests administrator approval and installs US English speech recognition and any required language components through its configured update source. Windows may need a restart. BATTO never starts this download just because you opened Settings.

This feature displays the words you dictate. It does not generate replies, enter text into an app or send a message.

1. Place the pointer near the area you want to mark before speaking.
2. Say **circle here**, **underline here** or **point here**. Use the configured wake phrase in wake mode. For a text note, hold the talk shortcut and say **write on screen hello world**. Release to show the words after “write on screen”. Notes are limited to 160 characters and require push to talk.
3. Use **Esc** or **clear annotations** to remove the mark. One mark is visible at a time. It disappears when the target changes, the next push-to-talk turn starts, or the target expires within 35 seconds of the initial command.

The temporary overlay lets clicks pass through. It stays at screen coordinates when the page scrolls and can appear in a screen share. Notes do not require screen capture. The separate **Read this area** command asks for approval before reading a small visible rectangle with Windows OCR. Check what is visible there first. OCR results stay in a local draft. Use **Alt + N** to dictate text.

## Resize the pill or launcher

Drag horizontally using the grip at the pill’s right end or the launcher’s lower-right corner. Double-click a grip to reset it. With the pointer over the window, use **Ctrl + wheel**. The launcher also supports **Ctrl + plus**, **Ctrl + minus** and **Ctrl + 0**.

Try **make the pill bigger**, **make the voice bar smaller**, **make the launcher bigger**, **make the interface smaller**, **reset pill size** or **reset launcher size**. The launcher and settings share a size. Changing it while hidden keeps it hidden. Zoom is limited to available screen space and resets on exit.

## Voice bar and model

Double-click the voice bar to open the launcher. The bar expands into one panel; use the collapse button to return to the bar. Transitions follow Windows animation settings. Frame pacing varies with the display and other work Windows is doing.

Under Voice, scroll down to **Appearance** and choose **System**, **Light** or **Dark**. Save to apply it to the launcher, settings, dialogs, bar and text notes. Their rims refract a local light pattern. Per-pixel transparency keeps the rounded corners clear. BATTO leaves system backdrop blur off to avoid a rectangular halo. The center tint is about 90% opaque. The app never samples the desktop for this effect. High contrast uses system surfaces. The stop square ends listening. Both thumbs appear only when BATTO asks for confirmation. Thumbs up approves the named proposal. Thumbs down declines it and stops listening. The × on a finished result dismisses it.

Try “get me the weekly report” on a page with a **Weekly reports** button. You can also open the launcher over that window, type the request and press Enter when there are no results. An inferred match needs approval. Auto can focus an explicitly named unique control. To activate a focused button, press it yourself.

Choose **Settings → Voice → Models** to check [local models](models.md) or turn either one off. **Test models** runs the selected helpers against fixed examples without a microphone or an active window lookup. Choose **Save settings** to keep your selection. Exact commands still work with both off. If a model is missing, extract the complete Windows ZIP again.

When Potion is enabled, you may see **Batto.Intent.exe** waiting in Task Manager. BATTO verifies the helper before starting it. It receives no microphone audio or window labels while idle. Each helper handles one match and exits. BATTO prepares the next one in the background. Turn off Potion and save, or quit BATTO, to release the waiting helper.

**Choose folder** inspects local GGUF headers only. You can browse without testing your microphone. Known Bonsai files can be checked against the trial fingerprint. BATTO cannot run those files.

## Custom shortcuts

Use the key button in Voice for the current mode. Push to talk has a hold shortcut. Wake word and Always listening share a toggle. In Shortcuts, select any of the eight actions and press the desired key or combination. BATTO shows the new assignment immediately. Esc cancels recording. Save settings applies the change. Back leaves it unsaved. Reset defaults restores the whole list after saving.

Use a single key such as F8, or Ctrl, Alt or Shift plus one key. Either key's release ends a hold. Bare modifiers, Windows-key combinations, Esc, F12, Print Screen, some system shortcuts, BATTO's local editing shortcuts and Alt + Y are reserved. A conflicting Windows registration leaves the current settings in place. Other programs can have local shortcuts that Windows does not report as global conflicts. Avoid plain letters and common editing keys if you still need them for typing. Shortcut capture uses the focused settings window. It installs no keyboard hook.

| Action | Default |
| --- | --- |
| Launcher | Ctrl + Space |
| Push to talk | Alt + B |
| Dictate a draft | Alt + N |
| Start or stop listening | Alt + L |
| Focus composer | Alt + J |
| Focus search | Alt + K |
| Scroll up | Alt + Page Up |
| Scroll down | Alt + Page Down |

Windows registers the three voice shortcuts only when voice is enabled, and the toggle only in a hands-free mode. Esc and the temporary confirmation shortcut Alt + Y remain fixed. The tray menu provides a way back to settings if the launcher shortcut is unavailable. The private keyboard check is available via `.\windows\tests\check.ps1 -PrivateKeys`. It uses a new desktop and disposable preferences.

## Hands-free sessions

1. In **Settings → Voice**, turn on **Enable voice**. **Wake word** accepts one to three English words with 3–32 characters including spaces. Use a distinctive phrase, such as “hello atlas”. Unusual names can be difficult for either recognizer. With the default “hey batto” setting, you can say **start voice** as a separate utterance, pause for the listening indicator, then give the command. Your own custom phrase does not enable that alternate wake.
2. **Save settings** remembers the choice without opening the microphone. **Save and listen** starts the session and hides the launcher. Use **Alt + L** or the tray menu to toggle the saved mode. The microphone always starts off when the application starts.
3. Say “hello atlas scroll down” in one go. Alternatively, say “hello atlas”, wait for **Ready for one command**, and start one command within six seconds in the original window and tab. A rejected attempt consumes the wake. **Always listening** skips the phrase. Leave a brief pause at the end and wait for the listening status before the next request.
4. The overlay stays visible while the microphone is open. Use the stop square, **Esc** or Stop in the tray to end the session. Opening, minimizing and hiding the launcher keep the session alive. Switch back to the window you want to control before speaking. Changing the launcher view cancels any pending action. Opening settings ends listening. Screen lock, a Windows suspend notification, a hidden overlay or repeated audio interruptions stops the session. Restart explicitly when ready.
5. These modes handle short, local commands. Dictation opens a preview after a separate hold or an explicit “type” or “dictate” request. When Auto is on, clear navigation commands can run without confirmation. In Always listening with Auto enabled, a clear command can open a known app or site. Nearby voices can do this too. Single-word directions and window moves still ask. While an exact app name is displayed, repeat the phrase on the bar (for example, **confirm launch** for a supported bundled-recognizer launch), choose Confirm, or use **Alt + Y** when offered. **No** or **Cancel** closes that prompt; **Stop** ends the session. A change of window or tab also retires approval. This does not verify who spoke. Only use hands-free control where people nearby expect the microphone to be active.

During hands-free sessions, BATTO keeps up to 480 ms of rolling audio onset in memory (pending confirmation replies retain the previous 280 ms limit) and recognizes speech locally. Extra context stops at a definite digital-silence break and is cleared between turns. Very quiet speech or background sounds may still fail to trigger capture. It waits for 600 ms of detected silence on ordinary hands-free commands, including scroll and focus. Only a standalone local stop or cancel hypothesis can shorten this to 240 ms; a partial action or direction cannot cut off the rest of a command. A steady, quieter sound after speech can end a turn after 760 ms. BATTO also filters stable hum and discards brief clicks. Wake and pending-reply turns retain their normal 500 ms window. Only a verified stop or cancel is accepted after an early cutoff. Segments reaching eight seconds are discarded. See [speech trials and limits](windows-speech-trials.md).

If Windows hears a single explicit app request such as **open Chrome** with only moderate confidence, BATTO can offer the exact installed app for confirmation. This never opens the app automatically. Unrelated speech, bare names, and compound instructions are not eligible for this recovery path. If no words register, **Settings → Test microphone** checks the input level locally without saving a recording.

If microphone buffers stop arriving for 1.5 seconds, BATTO discards the pending turn and tries one reconnect while listening is enabled and visible. A second failure within ten seconds stops listening. Repeat the command after reconnecting. Silent audio alone does not cause a reconnect.

Say **show timings** after a command to check the first microphone frame at session startup, the endpoint wait, final recognition and window binding, and routing. These stages can overlap with speech. They do not measure when another app finishes loading.

Nearby voices can use the wake phrase. Noise, quiet speech, pauses and interrupted audio can cause misses or split a correction into two commands. Hold the push-to-talk shortcut through pauses to control when recognition ends. BATTO does not log audio or background transcripts. Keeping the microphone active and running local recognition uses extra power. Each command stays tied to the window active when speech began. Avoid using voice for sensitive changes.

## Keyboard and privacy

- **Alt + J** focuses a message composer. **Alt + K** focuses a search field. **Alt + Page Up / Page Down** scrolls. For the typed equivalent, open the launcher with Ctrl + Space while the intended page is in front and choose an action within 18 seconds.
- **Ctrl + Tab** cycles All, Apps, Websites and Actions. **Ctrl + K** edits the selected alias. Save a short unique name using letters and digits, starting with a letter. An empty name removes the alias. New addresses appear for confirmation. Known shortcuts point to fixed HTTPS destinations. The bundled favicons are from GitHub, YouTube, Wikipedia and Reddit. Search itself makes no site requests.
- **Esc** clears the query, backs out of a panel or hides an empty launcher. The tray menu includes Stop and Quit. Close quits. For window moves, open over a resizable non-maximized window and choose Left half or Right half. Select Restore window for that same window to undo the last move.
- Open New snippet, enter a name and text, then press **Ctrl + S**. Snippets are limited to 64 entries of up to 4,096 characters. Deletion needs confirmation. Undo is available until the next change or exit. Settings, aliases and snippets use Windows current-user data protection at `%LOCALAPPDATA%\BATTO\desktop.v1`. A file BATTO cannot read is preserved. This protection does not isolate other programs running as the same user.
- Copy history is off by default. It holds up to ten texts copied through BATTO’s copy actions for at most 15 minutes in memory. Clear them in Privacy, disable history or quit. BATTO does not watch the system clipboard. Copying puts plain text on the Windows clipboard and requests exclusion from Windows clipboard monitoring. Clearing BATTO’s own list leaves the system clipboard alone. Keep secrets out of drafts, history and snippets.
- Push to talk uses one temporary memory buffer per hold. BATTO does not save recordings or require a model, browser extension, developer port, elevated launcher or online speech service.

## Browser scope and limits

The standalone Windows action path is C# and UI Automation. It addresses accessible browser controls without injecting scripts or attaching to a personal browser profile. The optional [private browser](navigation.md) uses a scoped DOM adapter inside a new BATTO-owned Chromium process. The Rust CLI fixture exercises separate logic. The launcher has no arbitrary DOM, shell, click, send, purchase, credential or page-edit action.

BATTO prepares reusable UI Automation queries on a background worker. It requests fresh results for each check and reads only candidate labels and read-only state in bulk. It disables implicit focus on scroll and uses focus-only selection on the original edit control. The production focus check requires the same foreground window and an exact global focused element match. A browser that does not expose a suitable accessibility pattern may refuse an action.

For tab actions, use Chrome, Edge, Firefox or Brave with a selected tab and a document exposed through accessibility. BATTO tracks the original window, process and start time, selected tab ID, document ID and eligible field IDs. It invalidates observed changes, checks the target again at dispatch and verifies the result. It never redirects a pending turn to a substitute. Windows and the provider are asynchronous. The checks cannot make an external UI update atomic. Use a fresh turn if the tab, title or field changes.

A writable, visible non-password editor must have a supported accessible label, such as “Message composer”, “Type a message”, “Search” or “Search this site”. Duplicates fail closed. Custom editors, multiple selected tabs in the accessibility tree, inaccessible pages, unsupported scroll providers, browser chrome and pages with many fields can be refused. BATTO checks the chosen pane before scrolling and waits for signs of movement. If the pane has changed, repeat commands can be refused. Try “scroll down half a page” or “scroll up one page” for a specific distance. An unverified scroll is never retried automatically. There is no blind mouse-wheel or keystroke fallback.

## Verification paths

```powershell
cargo test --locked --offline -j1 --tests -- --test-threads=1
cargo clippy --locked --offline -j1 --all-targets -- -D warnings
.\windows\tests\check.ps1
.\windows\tests\check.ps1 -Speech
.\windows\tests\check.ps1 -Flow
```

The `-Speech` check synthesizes phrases into memory and runs the installed desktop recognizer without recording or playback. The `-Flow` check uses a private desktop, generated speech, a fake app-launch recorder, and a synthetic microphone level to exercise the actual voice and Settings entry points. The ordinary suite uses synthetic identities and a temporary encrypted preferences file. The opt-in `-PrivateVoice -PrivateBrowser chrome` and `-PrivateVoice -PrivateBrowser edge` tests replace physical input and microphone access with deterministic generated frames on a private desktop. The `-PrivateTabs` test also changes tabs during generated speech. For isolated Chrome, Edge, Firefox and Brave tests see the [background commands](navigation.md#repeatable-background-checks). The separate opt-in `-Browser` integration experiment requires an idle interactive test session, Playwright Core and its own Chromium. It intentionally needs the foreground and should never be used during ordinary work. It is excluded from builds and background checks. The [original Rust browser harness](browser.md) is a simulation. The site films use staged captures from the Windows UI.

The fast path matches scroll commands from `windows/navigation.txt` and a table generated from `windows/commands.rs` at build time. See [the local model notes](models.md) for the optional fallback.
