# BATTO landing

Run `node preview.mjs` here, then open [the local preview](http://127.0.0.1:4278/). Ctrl+C stops the server. Restart after edits. The preview serves static assets and films and the [project README](../README.md) from memory on loopback only.

## Reading pages

The homepage footer links to [About](https://trybatto.vercel.app/about), [Docs](https://trybatto.vercel.app/docs), [Terms](https://trybatto.vercel.app/terms) and [Privacy](https://trybatto.vercel.app/privacy). Each page is static, with its own heading, topic links and canonical URL. Use the preview server for local testing so paths like `/docs` resolve. The pages work with JavaScript disabled.

Keep the setup guide and privacy notice in sync with the Windows release, including microphone modes, copy history and browser behavior. Review third-party terms when changing the models or host. The privacy page lists the public issue tracker for general questions. Do not post private details there.

## Preview film

The 44-second film follows voice commands from opening the launcher to stopping the microphone. “Open Reddit” and “Open the Codex subreddit” show the two built-in Reddit destinations. The addresses are illustrated. It combines native Windows captures with illustrated browser transitions and an example page at 1440 × 900 and 60 fps. It plays once in view with no audio or player controls. Click or tap anywhere on the film to pause or resume, or focus it and press Space or Enter. Reduced motion leaves the poster still unless the user starts playback. The page never records speech or controls the desktop.

The optional background check uses Playwright Core and its matching Chromium. Set NODE_PATH to the browser/node_modules folder after installing the lab dependencies. Run `node check.mjs v7` with a fresh numeric label. Set BATTO_AXE to 1 to include a locally installed axe-core. Only a temporary loopback server is used. Screenshots and a JSON report go into .qa. No build or external asset service is necessary to view the page.

To deploy the static site, stage the HTML files, `style.css`, `example.js`, `wind.svg`, `crest.svg`, `wordmark.svg`, `shakuhachi.webp`, `launcher.jpg`, `launcher.mp4`, `sitemap.xml`, `robots.txt` and `vercel.json`. The Vercel configuration serves clean URLs. Keep test output, preview scripts and development notes out of the public directory. Verify the four canonical paths, missing-page response and current release download after deployment.

See the [design notes](DESIGN.md) for the artwork and design references.
