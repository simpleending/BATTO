# BATTO on Windows

The first view introduces hands-free Windows control. A single motion graphic moves from the spoken launcher to GitHub, Reddit, r/codex and browser actions. The film uses the Segoe UI family throughout. The background and opening poster use the site’s warm paper #f6f5ef, seal red and charcoal. Keep the original app colors within the captured UI. The last two turns show a new address waiting for spoken approval and the microphone switching off.

## Concept

| Direction and anchor | Signature frame and feeling | Originality / fit / feasibility / portability |
| --- | --- | --- |
| Breath through bamboo. The voice bar shows the active listening session. | A calling crane and a shakuhachi frame the cut wordmark. A vermilion crown answers the sun. | 5 / 5 / 5 / 1 |
| A transcript on paper. An unfinished name remains a preview. | A cropped command fills the screen and resolves into a short line of type. Intimate, but hard to scan. | 3 / 4 / 5 / 4 |
| Two distances. A page scroll and a small correction use different steps. | Two fine ink horizons advance by different amounts on input. Precise, but less recognizable. | 4 / 4 / 4 / 3 |

The first direction connects breath, the Japanese instrument and BATTO’s lettering. Lower portability means a closer match to this product. The name and the flute share the first frame. The film starts on the voice bar, follows two scroll distances and search focus on an illustrated page, and ends with listening stopped. The hero stays above the film.

## System

Warm paper #f6f5ef, charcoal #1a1b19, ash #53554e, rule #cacac0 and seal red #b82e1e. Use the supplied cut vector wordmark as display type. Segoe UI carries text and Consolas carries commands. Align the heading, actions, example and voice setup to one margin. Twelve columns at wide sizes, a single reading order on phones. Keep the title broad, the illustration clear of letters, controls at least 44 pixels tall and the demo in document flow. Keep the film inline without player controls. Leave the poster still when the user requests reduced motion.

    crest + platform                                           GitHub
    BATTO                                        bamboo / disc
    voice and Auto                               wind
    local setup      try it
    -----------------------------------------------------------------
    full-width film with native captures
    -----------------------------------------------------------------
    Windows setup            local microphone and Auto

The hero gives hands-free use and the first spoken request priority. The two ink prints rest on the same line. Below 46rem they move under the instructions so the download remains within reach. The layout uses static HTML and CSS so both illustrations can load independently of the film.

The Awwwards listings for [Chande Bootcamp](https://www.awwwards.com/sites/chande-bootcamp-2026) and [197 Historias Ilustradas](https://www.awwwards.com/sites/197-historias-ilustradas) informed two choices. Use a natural setting to frame an invitation, then let illustration carry the idea so the center needs very little explanation. The crane calls across the page toward the instrument. Both images are original to BATTO.

The film keeps the voice bar in view as the first request opens the Windows launcher. Its paper border stays in place through the dark passages. The opening print returns at the end. On a phone the launcher and bar sit beneath the command and the search box moves closer for the result hold. The other pages share a horizon with birds, a sail, a mountain or bamboo. A single entrance settles into stillness for reading. Reduced motion skips that entrance.

## Design sources

Read-only Awwwards MCP 1.23.0 search and detail results for [Sakazuki](https://www.awwwards.com/sites/sakazuki), [PP Neue Montreal](https://www.awwwards.com/sites/pp-neue-montreal), [Fauna Robotics](https://www.awwwards.com/sites/fauna-robotics) and [Monet 100](https://www.awwwards.com/sites/monet-100) informed the limited palette, display lettering, use of icons and single illustration. These are design interpretations of public metadata. The artwork was generated for BATTO and encoded locally as a transparent WebP. No reference code or site screenshots are included.

The film, poster and fonts require no third-party embeds. The site serves local media on Vercel and uses installed fonts.

## About, Docs, Terms and Privacy

The four reading pages use the same static HTML and CSS as the home page. People deciding whether to try BATTO need to see how listening, approval and local storage work. Someone using the launcher should be able to find the exact shortcut with the microphone off.

Of the three concepts above, the breath through bamboo carries best from the landing page into a manual. The instrument gives way to fine, tapering ink lines crossing the sun. Its position changes between chapters. Keep the pages still while reading. The active page carries a vermilion dot. A short underline moves into place on hover and keyboard focus. Reduced motion keeps the change instant.

The masthead pairs a fluid, tightly tracked Segoe UI title with the wind print. Below a hairline, the first four columns hold a chapter index and the remaining eight hold the text. On phones, put navigation on a separate row, move the index above the text and keep the print alongside the page title. Commands use the existing monospace stack. Keep key labels distinct from links.

    crest + BATTO          About   Docs   Terms   Privacy       GitHub
    page title                                      wind across sun
    short introduction
    -----------------------------------------------------------------
    in this guide          heading and instructions
                           short command examples or reading text
    -----------------------------------------------------------------
    BATTO                  four destinations             Windows x64

The limited palettes in the saved Awwwards references above informed the two ink colors. The print and page layouts are original. Keep the GitHub header button alone on the home page. Reading requires no scripts or motion library.

## From the list to the article

Keep the paper and crest still. On Home or Blog, the chosen headline becomes the article title as the rest of the page comes into focus. The title sets the pace at 240 ms. Use the incoming line breaks so the reader sees one headline, even on a narrow screen.

Native cross-document View Transitions in style.css own this effect. The short opt-in in each participating head is covered by a single style hash. Chrome can check it before the external sheet arrives. Between sections, the titles roll past one another as the red sun moves to its place in the next print. The ink changes from left to right over 640 ms. The small red marker follows the same timing under the navigation links. The crest stays still. The body follows the title, with the outgoing text gone before the next lines appear. After scrolling, let the destination enter in place so an offscreen print never travels through the header.

The pageswap handler in navigation.js keeps fragment links, same-page navigation and browser history immediate. Commands, ZIP checks and downloads keep their ordinary behavior. Real anchors handle navigation and focus even with reduced motion, scripts disabled or no support for transitions.
