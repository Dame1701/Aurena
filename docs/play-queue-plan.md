# Play queue ("Up Next") — implementation plan

**Status:** ✅ COMPLETE — all phases done on branch `feature/play-queue`, **PR #82** (Azure DevOps) open against `main`.
**Closes:** feature-gap report §1(a) (no manual play queue / Up Next); §(c) Subsonic `savePlayQueue`/`getPlayQueue` stubs made real (as a separate per-client store).
**Prereq shipped:** the loop-mode reframe (PR #81, merged) — playback is driven by `Shuffle` + `LoopMode` axes; `ActiveNavigator => _overrideNavigator ?? ModeNavigator`.
**As-built key points:** `NextTrackSelection` carries an optional `TrackCollection` (gapless cross-collection advance); `QueueNavigator` decorator + `PlayQueueService` (context-resume state machine) over the mode navigator; row actions via host-contributed `ITrackContextAction`; Up Next transport flyout; persistence in the shared `AurenaContext` (`Aud_PlayQueueEntry`, self-contained rows carrying `MediaPoolId` so they resolve via the media pool at play time); Subsonic queue in `Aud_RemotePlayQueue`. Deferred: drag-reorder in the panel; enqueue from global-search results.

## What it is

Two gestures — **Play Next** (jump the queue) and **Add to Queue** (append) — feeding an ephemeral,
editable "Up Next" list that drains *before* the active collection resumes. Golden invariant:
**empty queue ⇒ playback behaves exactly as today.**

Distinct from the Jukebox: the Jukebox is a *takeover mode* (installs a navigator **override**,
forward-only, stops the engine when empty). The queue is a permanent, transparent **decorator** over the
everyday mode navigator that is usually empty.

## Decision taken

**Cross-collection queueing = generalise the advance seam** (chosen over the lower-risk coordinator + fresh-load
approach). Add an optional collection to `NextTrackSelection` so `CommitAdvanceTo` can switch collection+index
in one gapless step. This makes the queue a (nearly) pure navigator decorator and retires the Jukebox's latent
cross-album `_position` staleness. Higher blast radius (touches core playback) so it lands first, red-first.

## Grounding in current code (`Aurena.Audio/AudioPlayService.cs`)

- `ActiveNavigator => _overrideNavigator ?? ModeNavigator` — the Jukebox owns the single `_overrideNavigator`
  slot, so the queue **cannot** be an override; it lives *inside* `ModeNavigator` resolution so Jukebox
  clear-override lands back on the queue-aware path.
- Two advance paths:
  - **Gapless/crossfade** = `PeekNext` → preload → `TransitionStarted` → `CommitAdvanceTo`. `CommitAdvanceTo`
    only re-indexes *within the current collection* (`NextTrackSelection` carries no collection today).
  - **Fresh load** = `PublishTrackChange` → `MediaTrackChanged`, which *does* switch collections (how the
    Jukebox plays cross-album entries) but is a hard load, not gapless.
- `NextTrackSelection(ITrack Track, int Index)`, `PlaybackPosition(Collection, Index)`.

## Architecture

Mirror the Jukebox's split (thin navigator + stateful service), wired as a **decorator**:

- **`PlayQueueService`** — `IPlayQueue` (Core contract) + Audio impl. Owns the ordered queue *and* the frozen
  "context resume point". Host-level, not a plugin.
- **`QueueNavigator`** — decorates the axis-resolved `ModeNavigator`; installed permanently so
  `ActiveNavigator => _overrideNavigator ?? _queueNavigator`, `_queueNavigator` wraps `ModeNavigator`.

## Core state machine (the part to get right)

A queue is "play these next, *then resume the context where it would have been*." A queued track (esp.
cross-collection) hijacks `_position`, so the service holds a frozen **context cursor**:

- Enqueue into an **empty** queue: snapshot `contextCursor = current _position` (collection + index).
- Queue non-empty: `PeekNext` returns the head (carrying its own collection); `contextCursor` stays frozen;
  the inner navigator's state (shuffle history, etc.) does **not** advance.
- `OnAdvanced`: pop the head; don't touch the inner navigator.
- **Drain** (last head consumed): `PeekNext` returns `innerModeNavigator.PeekNext(contextCursor)` — resuming
  the context via a collection-carrying selection — then clear the snapshot; normal playback resumes.
- `PeekPrevious`/`HasPrevious` delegate to the inner navigator (queue is forward-only; "previous" walks
  context history — matches every mainstream player).

## Phases / commits

**Phase 0 — Generalise the advance seam** *(self-contained, ships value alone; land first)*
- `NextTrackSelection(ITrack Track, int Index, TrackCollection? Collection = null)` — `null` = "same
  collection" (back-compatible with all existing navigators).
- `CommitAdvanceTo`: adopt `selection.Collection ?? current.Collection`; when it differs, fire
  `OnCollectionChanged` and swap `_position` collection+index in one gapless step.
- Migrate the Jukebox navigator to carry its collection (retires the cross-album staleness).
- Red-first: a cross-collection selection advances collection **and** index; existing same-collection tests
  unchanged.

**Phase 1 — Decorator skeleton + passthrough**
- `IPlayQueue`/`PlayQueueService` (empty), `QueueNavigator` decorator, wire into `ActiveNavigator`/`ModeNavigator`.
- Prove passthrough: full `Aurena.Tests` suite green unchanged + explicit "empty queue ⇒ delegates to inner" tests.

**Phase 2 — Enqueue + queue behaviour**
- Command event `EnqueueTrackRequestedEvent(TrackCollectionSnapshot, int Index, QueuePosition {Next, End})`
  marked `IAppCommand`; applied on the lane by a `PlayQueueService` handler (AURBUS002-safe — UI/remote/
  assistant publish, the handler mutates). Immutable snapshot payload keeps clear of `AUREVT001`.
- Implement the context-resume state machine. Same-collection first, then cross-collection (Phase 0 unlocks
  both — same code path, the selection just carries a collection or not).
- Red-first: drain resumes context at the right next track; shuffle history preserved across a queue;
  cross-collection head plays then context resumes.

**Phase 3 — UI: gestures**
- Host-provided row context-menu actions **"Play Next"** / **"Add to Queue"** on every track list (Albums,
  Playlists, Retro, search) — publish the command. Highest-value, lowest-risk slice.

**Phase 4 — UI: the Up Next panel**
- Transport "Up Next" button + flyout: queued entries with drag-reorder / remove, reusing Jukebox queue VM
  patterns (`JukeboxQueueItemViewModel`). Hidden/disabled in Jukebox shell mode.

**Phase 5 — Persistence + Subsonic** *(closes gap §(c) too)*
- Persist the queue across relaunch (mirror `JukeboxQueuePersister`; entries store ids + metadata, re-hydrate
  via `ITrackStore`).
- Make Subsonic `savePlayQueue`/`getPlayQueue` real.

## Boundaries & interactions

- Host-level, in `Aurena.Core`/`Aurena.Audio` next to the built-in navigators — Albums/Playlists/Retro all
  feed it, so it's mechanism, not a plugin's policy.
- **Jukebox**: untouched. While its override is installed the queue decorator is bypassed (inert); the queue
  UI hides in Jukebox mode. They only meet at `ITrackNavigator`.
- Enqueue payloads are immutable `TrackCollectionSnapshot`s (a blessed bus type).

## Open decisions (defaults chosen; revisit if needed)

1. **Queue vs "Play" a new context** — starting a new album resets the base context; explicit queue entries
   **persist** on top (foobar/Spotify behaviour). *Default: persist.*
2. **Panel contents** — MVP shows only explicit queue entries; showing upcoming *context* tracks beneath them
   is a Phase 4 nice-to-have.
3. **Crossfade** — cross-collection queue jumps are gapless via Phase 0; whether a crossfade *window* applies
   across a collection switch is a small follow-up (default: gapless swap, no fade across contexts).

## Resume checklist

- [x] Phase 0: `NextTrackSelection` carries collection; `CommitAdvanceTo` adopts it; Jukebox navigator migrated (`54588e0e`)
- [x] Phase 1: `QueueNavigator` decorator + `PlayQueueService` skeleton; passthrough proven (`1ba67a0e`)
- [x] Phase 2: enqueue command + context-resume state machine (same- + cross-collection) (`90e0a634`)
- [x] Phase 3: Play Next / Add to Queue row actions — Albums/Playlists/Retro (`d455bb8f`); global search deferred (GlobalSearchResult, not ITrack)
- [x] Phase 4: Up Next transport panel — list + per-item remove + clear + count badge (`9d7326e1`); drag-reorder deferred
- [x] Phase 5a: persist Up Next across relaunch — shared SQLite `Aud_PlayQueueEntry`, self-contained entries (`5a65c651`)
- [x] Phase 5b: Subsonic `savePlayQueue`/`getPlayQueue` real — separate per-client store `Aud_RemotePlayQueue` (`394b2518`)

**Feature complete.** Remaining niceties (optional): drag-reorder in the Up Next panel; enqueue from global search results.
