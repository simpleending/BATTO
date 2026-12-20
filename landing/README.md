# BATTO landing

Run `node preview.mjs` here, then open [the local preview](http://127.0.0.1:4278/). Ctrl+C stops the server. Restart after edits. The preview serves static assets and films and the [project README](../README.md) from memory on loopback only.

The 13-second film opens with the compiled Windows launcher, then shows the voice bar. It uses real WPF captures in a silent 1440 × 900 motion graphic at 60 fps. The poster stays still until playback is requested. The steps beside the film give an equivalent written walkthrough. The page never listens to speech or controls the desktop. Copy writes the displayed Cargo command to your clipboard on request.

The optional background check uses Playwright Core and its matching Chromium. Set NODE_PATH to the browser/node_modules folder after installing the lab dependencies. Run `node check.mjs v7` with a fresh numeric label. Set BATTO_AXE to 1 to include a locally installed axe-core. Only a temporary loopback server is used. Screenshots and a JSON report go into .qa. No build or external asset service is necessary to view the page.

See the [design notes](DESIGN.md) for the artwork and design references.
