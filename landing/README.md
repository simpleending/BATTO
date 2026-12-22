# BATTO landing

Run `node preview.mjs` here, then open [the local preview](http://127.0.0.1:4278/). Ctrl+C stops the server. Restart after edits. The preview serves static assets and films and the [project README](../README.md) from memory on loopback only.

## Reading pages

The homepage footer links to [About](https://trybatto.vercel.app/about), [Docs](https://trybatto.vercel.app/docs), [Terms](https://trybatto.vercel.app/terms) and [Privacy](https://trybatto.vercel.app/privacy). Each page is static, with its own heading, topic links and canonical URL. Use the preview server for local testing so paths like `/docs` resolve. The pages work with JavaScript disabled.

Keep the setup guide and privacy notice in sync with the Windows release, including microphone modes, copy history and browser behavior. Review third-party terms when changing the models or host. The privacy page lists the public issue tracker for general questions. Do not post private details there.

## Preview film

The 47-second film opens on the voice bar. “Open launcher” resolves to the Windows panel before “Launch Chrome” appears. It combines native Windows captures with illustrated browser transitions and an example page at 60 fps. The wide film is 1440 × 900. Screens up to 36 rem wide start with a separately composed 900 × 1220 portrait film. Both run for 47 seconds. The site never records speech or controls the desktop.

The silent film can buffer as you scroll toward it and starts when most of it is in view. Data Saver skips early buffering where the browser reports that preference. It pauses offscreen or in a background tab and stops at the last frame. There are no player controls, chapters or replay links. The opening poster matches the first frame and stays visible if autoplay is blocked. Reduced motion and disabled scripts show the launcher result as a still. A text description covers the commands and their results.

The optional background check uses Playwright Core and its matching Chromium. Set NODE_PATH to the browser/node_modules folder after installing the lab dependencies. Run `node check.mjs v7` with a fresh numeric label. Set BATTO_AXE to 1 to include a locally installed axe-core. Only a temporary loopback server is used. Screenshots and a JSON report go into .qa. No build or external asset service is necessary to view the page.

To deploy the static site, stage the HTML files, `style.css`, `example.js`, `wind.svg`, `voice.png`, `scroll.png`, `crest.svg`, `wordmark.svg`, `shakuhachi.webp`, `launcher.jpg`, `launcher-start.jpg`, `launcher.mp4`, `portrait.mp4`, `portrait-start.jpg`, `portrait.jpg`, `sitemap.xml`, `robots.txt` and `vercel.json`. The Vercel configuration serves clean URLs. Keep test output, preview scripts and development notes out of the public directory. Verify the four canonical paths, missing-page response and current release download after deployment.

See the [design notes](DESIGN.md) for the artwork and design references.
