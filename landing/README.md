# BATTO landing

Run `node preview.mjs` here, then open [the local preview](http://127.0.0.1:4278/). Ctrl+C stops the server. Restart after edits. The preview serves static assets and films and the [project README](../README.md) from memory on loopback only.

## Reading pages

Use the preview server to test clean URLs. The header links to [Docs](https://trybatto.vercel.app/docs), [Blog](https://trybatto.vercel.app/blog), [Releases](https://trybatto.vercel.app/releases) and [About](https://trybatto.vercel.app/about). The footer also links to Terms and Privacy. All pages work with JavaScript disabled. Add each new article to the blog index, `readingPages` in `preview.mjs` and `sitemap.xml`. Use root-relative paths for assets and links in nested articles.

The command finder and ZIP verification are optional enhancements. Keep the full list and manual PowerShell check in HTML. Both tools run in the browser with network connections disabled by the page policy. Avoid analytics and third-party dependencies on these pages.

Keep the setup guide and privacy notice in sync with the Windows release, including microphone modes, copy history and browser behavior. Review third-party terms when changing the models or host. The privacy page lists the public issue tracker for general questions. Do not post private details there.

## Publishing a Windows release

The homepage download uses GitHub’s latest stable release and the fixed asset name `BATTO-Windows-x64.zip`. The Docs and Release notes pages pair a specific ZIP with its checksum and file manifest. Keep all three links on the same tag.

1. Confirm the published tag and asset names against `windows/RELEASE_VERSION`. Check that the latest URL and the versioned URL resolve to the same archive.
2. Update the version badge in `index.html`, the package links and size in `docs.html`, and the notes, date, version, package size and SHA-256 in `releases.html`. Set the exact archive byte count on the digest’s `data-bytes` attribute. Keep historical sections linked to their own tags. Use GitHub’s release date in UTC.
3. Run the landing checks. Compare the visible digest to the published checksum. Verify both downloads and test a direct article URL after deploying.

## Preview film

The 47-second film opens on the voice bar. “Open launcher” resolves to the Windows panel before “Launch Chrome” appears. It combines native Windows captures with illustrated browser transitions and an example page at 60 fps. The wide film is 1440 × 900. Screens up to 36 rem wide start with a separately composed 900 × 1220 portrait film. Both run for 47 seconds. The site never records speech or controls the desktop.

The silent film can buffer as you scroll toward it and starts when most of it is in view. Data Saver skips early buffering where the browser reports that preference. It pauses offscreen or in a background tab and stops at the last frame. There are no player controls, chapters or replay links. The opening poster matches the first frame and stays visible if autoplay is blocked. Reduced motion and disabled scripts show the launcher result as a still. A text description covers the commands and their results.

Set `BATTO_TEST_ZIP` to the path of the matching public release archive to exercise the real SHA-256 comparison and a one-byte change in an in-memory copy. The test never opens the program or modifies the file.

The optional background check uses Playwright Core and its matching Chromium. Set NODE_PATH to the browser/node_modules folder after installing the lab dependencies. Run `node check.mjs v7` with a fresh numeric label. Set BATTO_AXE to 1 to include a locally installed axe-core. Only a temporary loopback server is used. Screenshots and a JSON report go into .qa. No build or external asset service is necessary to view the page.

Stage the HTML pages including `blog/`, plus `style.css`, `example.js`, `navigation.js`, `commands.js`, `verify.js`, `wind.svg`, `voice.png`, `scroll.png`, `crest.svg`, `wordmark.svg`, the four WebP illustrations, both MP4 files, the four JPEG posters, `sitemap.xml`, `robots.txt` and `vercel.json`. Keep the directory layout intact. The Vercel configuration serves clean URLs. Keep test output, preview scripts and development notes out of the public directory. Verify every path in the sitemap and the missing-page response after deployment.

See the [design notes](DESIGN.md) for the artwork and design references.
