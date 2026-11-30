# Knowledge

Knowledge documents are reference material: how things are, what we learned, and facts the
project depends on. Examples are the design and branding document, the findings of a spike, and
notes on how the Immich API behaves.

A knowledge document describes. It doesn't decide and it doesn't promise:

- If it records why a choice was made, it's an [ADR](../adr/README.md).
- If it states what a capability must do, it's a [spec](../specs/README.md).
- If it's work to do, it's a [GitHub Issue](https://github.com/bradreimer/fibotrail/issues).

## Rules

- One topic per file, named `short-title.md` in lowercase with hyphens.
- Images live in `images/`. Every image is used by at least one document.
- Say where the knowledge came from and when, so a reader can judge how current it is.
- List every document in the index below.

## Index

| Document | What it covers | Source |
| --- | --- | --- |
| [design-and-branding.md](design-and-branding.md) | Brand, experience, and architecture for version 1 | Exported from the design document on 2026-11-15. ADR-004 and ADR-005 replace its stack table and its Docker secret setup. The first run and sign-in spec replaces the published port in its compose example |
| [immich-api-findings.md](immich-api-findings.md) | What Immich returns for dates, positions, and place names, with made-up responses for tests | The spike, #12, run against Immich 3.4.1 on 2026-11-15 |
| [web-app-development.md](web-app-development.md) | How to run and change the web app, regenerate the API types, and redraw the icons | Written with the app shell, #6, on 2026-11-15 |
| [accessibility-checklist.md](accessibility-checklist.md) | The accessibility checks that tests make, and the manual checks to run on an iPhone before a release | Written for the release, #24, on 2026-11-15. The tests are in `apps/web/src/accessibility/` |
| [first-scan-and-replay-checklist.md](first-scan-and-replay-checklist.md) | The steps to scan the real library, prove Immich is only read, and run the replay test | Written for #7, #8, and #24 on 2026-11-15, from the specs. Not run yet |
| [self-hosting.md](self-hosting.md) | How to install with Docker Compose, configure, back up, keep private, update, and reset Fibotrail, and how to convert Qstarz logs | Moved from the README on 2026-11-29 for #227. Written for #24 and updated with each feature since. The install command was run against Immich 3.4.2 on 2026-11-29 |
| [readme-screenshots.md](readme-screenshots.md) | What the README screenshots show, which data they use, and how to capture them again | Written for #227 on 2026-11-29, from the captures of the `edge-ad4692d` image |
