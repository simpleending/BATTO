# Guided control on Windows

Start with **Settings → Voice → Practice commands**. Type a request in the practice box and press Enter, or use your push-to-talk key. The exercise stays inside BATTO. On a real page, return to the app before speaking. You can also press **Ctrl + Space**, type the action and press Enter while BATTO still has the original window.

## Work with the controls you can see

| Goal | Try |
|---|---|
| Get help | “What can I say here?” or search Actions in the launcher |
| Inspect a busy page | “Show reply boxes”, “show links”, “show headings” or “show numbers” |
| Pick and correct | “Show the second one”, “no, the one under Alex”, “what does this do?”, “focus it” |
| Use a number | “Focus two” or Alt + 2 where the shortcut is free. Say “more numbers” for the next nine. |
| Find a visible label | “Find installation on this page”, “next match”, “previous match” |
| Switch | “Show tabs”, “switch to the GitHub tab”, “next tab” or “previous tab” |
| Move | “Scroll down half a page”, “scroll sidebar down”, “scroll back”, “scroll to top” |
| Get a pointer | “Show grid”, “grid two”, “point there” or “monitor two” |
| Restrict voice | “Only this app”. Say “all apps again” there to release it. This restricts voice commands by process name. |
| Review timing | “Show timings” shows recent audio-end and result timing. It is not a microphone latency test. |

Numbers expire after ten seconds. BATTO checks identity, bounds and the visible results again before using one. If content moves, ask for fresh numbers. “Show” leaves focus alone. “Focus” never presses a button. “Open it” can propose a readable HTTPS link for approval. Opening a link uses the configured browser and ends that turn. No subsequent action assumes which tab or profile opened.

Chrome and Edge use Windows accessibility without a required extension. Page find covers visible accessible labels. It can miss canvas text, virtualized rows and offscreen content. Named scrollers need an accessible name and a scroll provider. Zoom requires a provider with Windows Transform2 zoom. If unavailable, use the browser’s own zoom keys. History navigation can report an unverified change. Inspect the result before trying again.

The grid never clicks. Refine it until the rectangle is small and inside the active window. “Read this area” asks permission to use Windows OCR for that rectangle. The Windows language pack must support OCR. Keep confidential data and other windows out of view. BATTO discards its pixel buffer after recognition. Text is shown for review and cannot authorize actions.

## Words and shortcuts

Under **Settings → Voice**, choose a preferred browser, scroll distance and whether to highlight named targets first. **Words & shortcuts** accepts one rule per line. Use a process name without the .exe suffix, or * for any app. Save with Ctrl + S. Delete a line and save to forget it.

```text
chrome | word | russ | Rust
chrome | scroll | size | small
* | site | docs | https://docs.rs/releases/search?query={q}
* | routine | browse | scroll down then show links
```

Try “search using docs async” or “run routine browse”. The site host is fixed. BATTO encodes the query and shows the destination before opening it. Words change drafts. They never grant permission to an app. A routine uses two or three steps in the same document. Start with a scroll and end with another scroll, a preview or a focus. There are no arbitrary scripts, implicit clicks or cross-tab continuations. Esc cancels remaining work. A completed scroll stays where it landed.

## Writing

Hold **Alt + N** or say “type I will review this afternoon” to preview the recognized text. For a draft you can revise by voice, try “draft a reply saying I will review this afternoon”. Say “make that tomorrow morning”, “make it shorter” or “undo that change”. Shortening removes a few filler phrases locally. Say “spell it r u s t” for the last word, then “remember that spelling” to review a local correction. “Use snippet signature” opens a saved snippet as a draft. You can type draft commands into the box under the preview.

“Rewrite this” requires selected text in a supported plain Windows Edit control. The Insert button is deliberately limited to these controls. It checks the original window, field, focus, selection, length and edit limit before requesting one undoable replacement. If the field expires, changes or lacks the necessary support, keep the draft and copy manually. No paste keystroke or automatic Send is used. Avoid storing secrets in drafts, snippets or rules.

## Reproduce the checks

Use the x64 toolchain in the [build instructions](../README.md#build-and-test) and a Windows SDK with versioned UnionMetadata. Run the checks sequentially.

```powershell
.\windows\tests\check.ps1 -Speech
.\windows\tests\check.ps1 -PrivateKeys
.\windows\tests\check.ps1 -PrivateGuide -PrivateBrowser chrome
.\windows\tests\check.ps1 -PrivateGuide -PrivateBrowser edge
.\windows\tests\check.ps1 -PrivateTabs -PrivateBrowser chrome
.\windows\tests\check.ps1 -PrivateVoice -PrivateBrowser edge
.\windows\tests\check.ps1 -Flow
```

The private tests create an isolated desktop, use disposable browser profiles and substitute a test-only foreground gate. They cannot prove behavior with your microphone, desktop focus, extensions or display arrangement. The optional [CPU comparison](windows-speech-trials.md) never changes the runtime model.
