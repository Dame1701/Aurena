# Aurena v1.1.0 — release notes

*First release since 14 July 2026.* Changes are ranked by user-facing value: new
capabilities first, then the architecture that enabled them, then robustness and polish.

## Headline features

| # | Change | What it delivers | PR |
|---|--------|------------------|-----|
| 1 | **Subsonic streaming transcode** | The embedded Subsonic server transcodes on the fly, so remote clients (DSub, Substreamer…) can stream **any** track in a playable format — including retro chiptunes, which are synthesised to live PCM and encoded as they play. Honours client `format`/`maxBitRate` requests and caches results for seekable replay. | 43 |
| 2 | **Export to a different audio format** | Export any album, playlist or podcast to a folder, re-encoded to your chosen format — **MP3, FLAC, AAC (M4A), OGG or Opus** — or copied in its original format. Retro tunes are rendered and encoded too. Runs on the workflow engine with a live file-name preview and pre-flight validation. | 31, 32 |
| 3 | **Many more retro formats** | The retro engine now wires the full NostalgicPlayer agent set (~46 formats), so a much wider range of chiptune/tracker files play. | 44 |
| 4 | **Atari SAP / POKEY playback** | Added support for Atari 8-bit SAP tunes (ASAP/POKEY), with its own settings. | 40 |
| 5 | **Global search** | Search is centralised into one unified experience across the app instead of per-area search views. | 41 |

## Platform: the workflow engine

| # | Change | What it delivers | PR |
|---|--------|------------------|-----|
| 6 | **Node-based workflow engine** | A major re-platforming: long-running operations are now composable workflow graphs. This is the foundation the items below (and export) build on. | 31 |
| 7 | **Media scan as a workflow** | Library scanning runs on the engine — more visible, cancellable and retryable — with assorted scan improvements. | 35, 39 |
| 8 | **Artwork scan as a workflow** | Artwork fetching moved onto the engine. | 34 |
| 9 | **Podcast relocation as a workflow** | Podcast file relocation moved onto the engine. | 36 |
| 10 | **Workflow retries** | Cancelled or failed workflows can be retried rather than restarted from scratch. | 37 |

## Polish & fixes

| # | Change | What it delivers | PR |
|---|--------|------------------|-----|
| 11 | **Skin customisation & toggle UI** | Expanded skin customisation and a reworked toggle control. | 21, 23 |
| 12 | **Library load flicker fixed** | No more empty-state flicker when the library tab first loads. | 38 |
| 13 | **Retro streaming fix** | Retro tracks no longer fail on clients that force `format=raw` — they now transcode instead of serving unplayable bytes. | 46 |
| 14 | **Artwork/label log fixes** | Fixed a null-artwork error and a mislabelled UI element. | 22, 24 |

## Under the hood (not user-visible)

| # | Change | PR |
|---|--------|-----|
| 15 | Immutable bus events + playlist snapshot boundary (concurrency safety) | 26, 25 |
| 16 | OpenTelemetry message-bus tracing + traceability naming | 27, 29, 30 |
| 17 | UK-English event renames, formatting/header cleanup, code-review remedies | 28, 42, 45 |
| 18 | GitHub mirror pipeline for the Azure repo | 33 |

---

*PR numbers refer to the Azure DevOps pull requests merged between 15 July and 5 August 2026.
AY playback shipped before this release (2 July) and is not listed here.*
