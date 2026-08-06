# Loudness / ReplayGain — design plan

Per-track loudness normalisation (ReplayGain 2.0 / EBU R128). Machine-produced
gain values, stored Core-side, applied at playback, shown by a cross-boundary
indicator. **Modelled deliberately on the existing Ratings feature** — same
`(SourceId, TrackId)` identity, same write-gated-cache + write-through service,
same reusable UI control pattern — with a handful of principled divergences noted
below.

Status: **design agreed, not started.**

## 1. Decisions locked

- **Storage: Core database is canonical.** One row per track, keyed
  `(SourceId, TrackId)` — the same composite key Ratings uses, so retro *subsongs*
  (each already its own `RetroTrack` row with its own `TrackId`) are handled for
  free, no per-subsong special-casing.
- **Album sidecars: opportunistic mirror only.** Album.Plugin subscribes to the
  loudness-changed event (filtered to its `SourceId`) and mirrors the value into
  its existing `TrackSidecar` for portability/re-import. Core never learns what a
  sidecar is. **Retro gets no sidecar** — DB-only.
- **Ownership: Core, exactly like Ratings.** New `TrackLoudness` value + entity in
  `Aurena.Core/Models`, `ILoudnessService` in `Aurena.Core`, `LoudnessService` +
  EF config in `Aurena.Infrastructure`. The `public` surface is justified the same
  way Ratings' is (Core-shared contract), not a boundary leak.
- **Track-model property: yes.** Mirror `IRatableTrack` → new
  `ILoudnessCapableTrack` adding a transient hydrated `Loudness?` property; both
  `AlbumTrack` and `RetroTrack` implement it, hydrated in their ViewModels from
  `ILoudnessService`.
- **Analysis runs as a background scan, expressible as a workflow.** The analyser
  **workflow node is generic — it names no domain noun** (no "album", "subsong",
  "episode"). It consumes a PCM stream (via the existing `IDecodableSourceProvider`
  / transcoder seam) and emits a loudness value; the plugin contributes *which*
  tracks to enumerate, and `ILoudnessService.SetLoudnessAsync` is the sink. This is
  the CLAUDE.md engine rule: mechanism in the node, policy in the plugin.

## 2. What copies straight from Ratings

| Ratings | Loudness |
|---|---|
| `TrackRating` entity, PK `(SourceId, TrackId)`, table `Aud_TrackRating` | `TrackLoudness`, same key, `Aud_TrackLoudness` |
| `IRatingService` (Aurena.Core) | `ILoudnessService` (Aurena.Core) |
| `RatingService` — write-gated cache, write-through DB, hydrate on startup via hosted-service initializer | `LoudnessService` — identical shape |
| `TrackRatingChangedEvent : IIntegrationEvent` (notification, no `IAppCommand`) | `TrackLoudnessChangedEvent : IIntegrationEvent` (notification) |
| VMs hydrate from service, subscribe to event, `OnUi(...)` refresh | Same, filtered by `SourceId` per plugin |
| `StarRatingControl` reusable across all track lists | reusable read-only loudness badge |

## 3. Where loudness must diverge from Ratings

1. **Row-absence cannot be a sentinel.** Ratings overloads `0 = unrated = no row`.
   Loudness can't: a track measured at exactly **0 dB gain is a valid result**, and
   "not yet analysed" is a distinct state the indicator must show. So **presence =
   analysed, absence = unanalysed**; the cache value is `Loudness?`, never a bare
   number.
2. **The value is a record, not an int.** Track gain, album gain, track peak, album
   peak, and the raw integrated LUFS + reference level. **Album gain is
   denormalised onto each track row** (Ratings-style simplicity) rather than a
   second album-keyed store.
3. **Three writers, none of them a user click:** (a) tag-read at scan time —
   `TrackScanService` calls `SetLoudnessAsync` when a file already carries
   `REPLAYGAIN_*` / `R128_*` tags (the free path; lights the indicator green on
   import with zero decode), (b) the R128 workflow node, (c) never. All funnel
   through the one Core service. Writes arrive off the UI thread from background
   work, so the event-driven refresh matters more than for Ratings (indicator
   changes with no user action) — `OnUi` marshalling already covers it.
4. **The indicator is read-only** — simpler than `StarRatingControl`. A small state
   badge (*unanalysed / analysing / analysed / failed*) with the numeric gain in a
   tooltip. No two-way binding, no write-back `ReactiveCommand`.
5. **Loudness has a playback consumer Ratings never had.** `GStreamerPcmBridge`
   reads the now-playing track's loudness and applies it as a **pre-EQ gain stage**
   (composes with, doesn't fight, the existing Auto-EQ curve). Track-gain vs
   album-gain is chosen by playback context (whole-album playback → album gain;
   shuffle/single → track gain) — standard ReplayGain behaviour. This is the one
   genuinely new seam; it's where the real audio work is.

## 4. Background scan: cancel / resume correctness

The DB store is its own checkpoint — no separate progress file. Resume is a query:
*tracks with no loudness row → analyse those.* Cancel needs no special handling;
restart re-runs the query. Two correctness conditions:

- **Resume unit = album (for files) / file (for retro), not the individual track.**
  Album gain needs the whole album analysed together; cancelling mid-album leaves
  track gains but no computable album gain until the album is complete. Retro
  renders all a file's subsongs in one pass.
- **Record a terminal `Failed` state (or attempt count).** A corrupt/undecodable
  file stays absent from the store forever, so a naive absence-based resume
  re-hammers it on every restart. `Failed` folds into the tri-/four-state
  indicator.

## 5. The two indicator states beyond analysed/unanalysed

`Unanalysed` (no row) · `Analysing` (transient, in-flight) · `Analysed` (row with
values) · `Failed` (row marked, skip on resume). The badge reads directly off
`ILoudnessService`; the "analysing" state is driven by the scan/workflow progress,
not stored per-track long-term.

## 6. Settings — a new panel in the AudioProcessing editor

Loudness gets its own settings sub-panel alongside the existing Equaliser /
Crossfade / VuMeter panels in `Aurena.UI/Editors/AudioProcessing/`
(`AudioProcessingEditorViewModel` + a new `LoudnessSettingsView`). It follows the
established settings pattern exactly:

- `LoudnessSettings` config in `Aurena.Core/Configuration` (mirrors
  `EqualiserSettings`), persisted via `SettingsPersistenceService`, broadcast as
  `LoudnessSettingsChangedEvent : IIntegrationEvent` that `GStreamerPcmBridge`
  subscribes to and applies to its pre-EQ gain stage.
- Standard ReplayGain controls: **enable** toggle · **gain mode** (Track / Album /
  Auto-by-context) · **pre-amp** (dB) · **prevent clipping** (peak-limit using the
  stored peak) · **fallback gain** for un-analysed tracks. This toggle is what makes
  the whole feature opt-in and non-destructive.
- Because the bridge already reacts to `EqualiserSettingsChangedEvent`, wiring a
  second settings event into the same subscriber is a small, symmetric change.

## 7. Open questions before code

- Analyser implementation for tag-less files: GStreamer `rganalysis`/`level`/ebur128
  element (reuses the existing GStreamer dependency — preferred) vs a managed lib vs
  ffmpeg `loudnorm`. Leaning GStreamer.
- Confirm the workflow-node input abstraction: `IDecodableSourceProvider` already
  yields on-demand PCM for retro; the transcoder opens file PCM. The node should
  take "something that yields PCM" so one node covers both source types.

## 8. Build sequence (red-first per CLAUDE.md)

1. `TrackLoudness` value + entity + EF config + migration (`Aud_TrackLoudness`),
   `ILoudnessService` + `LoudnessService` + initializer + `TrackLoudnessChangedEvent`
   (classified `IIntegrationEvent`). Mirror Ratings; tests on cache/write-through.
2. `ILoudnessCapableTrack`; `AlbumTrack` + `RetroTrack` implement it; hydrate in VMs.
3. Read-only loudness badge control in `Aurena.UI/Common`; wire into album, retro,
   global-search track rows.
4. Scan-time tag-read producer in `TrackScanService` (the free path). Red-first:
   a file with `REPLAYGAIN_*` tags surfaces a loudness row after scan.
5. Generic R128 analyser workflow node (mechanism only) + per-plugin enumeration
   (policy) + `Failed`/resume semantics.
6. Playback application in `GStreamerPcmBridge` (pre-EQ gain, album-vs-track by
   context).
7. `LoudnessSettings` + `LoudnessSettingsView` panel in the AudioProcessing editor
   + `LoudnessSettingsChangedEvent` wired into the bridge gain stage.
8. Album sidecar mirror (Album.Plugin subscriber → `TrackSidecar`).
