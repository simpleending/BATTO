# BATTO landing

Run `node preview.mjs` here, then open [the local preview](http://127.0.0.1:4278/). Ctrl+C stops the server. Restart after edits. The preview serves six static assets and the [project README](../README.md) from memory on loopback only.

Confirm **scroll down** and then **A little more**. Watch the red mark move. Try **Open Chrome** or type **launch Chrome**. Press Esc to reset. This page uses only local JavaScript. It never records speech or controls the computer. Copy writes the displayed Cargo command to your clipboard on request.

The optional background check uses Playwright Core and its matching Chromium. Set NODE_PATH to the browser/node_modules folder after installing the lab dependencies. Run `node check.mjs v7` with a fresh numeric label. Set BATTO_AXE to 1 to include a locally installed axe-core. Only a temporary loopback server is used. Screenshots and a JSON report go into .qa. No build or external asset service is necessary to view the page.

See the [design notes](DESIGN.md) for the artwork and design references.
