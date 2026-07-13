# Refactor plan — `ITrackNavigator` (unify next-track strategy + previous + Jukebox override)

Status: **plan, awaiting approval.** To be executed as one change (all phases together), not incrementally shipped.

> **Resuming cold?** This doc is self-contained. Read it top to bottom, then read the companion
> `docs/technical/playback-collection-boundary.md` for the surrounding playback model (single-writer
> `AudioPlayService`, `TrackCollectionSnapshot`, the two flows). **One decision is still open: D2** (mode-aware
> manual skip) — confirm it before starting Phase 3. Everything else is decided.

## Goal

Replace three separate, partly-inconsistent mechanisms for "what track plays around the current one" with
one bidirectional abstraction:

- the `TrackPlayMode` enum switch inside `AudioPlayService` (`Normal` / `Shuffle` / `Repeat`),
- the `NextTrackProvider` / `TrackAdvancedByProvider` delegate pair (Jukebox's override), and
- the mode-**ignorant** manual-skip path (`OnSkipRequested` does naive `±1`).

into implementations of a single interface, **`ITrackNavigator`**.

### Why (the payoff)

- **Cohesion:** each mode's logic (and, for shuffle, its state) lives in one named, unit-testable class.
- **Smaller `AudioPlayService`:** the shuffle queue/lock and the `ComputeNextTrackIndex` switch leave the service.
- **Deletes duplication:** the delegate *pair* (always set/nulled together at ~4 Jukebox sites) becomes one
  object set/cleared once.
- **Fixes a latent inconsistency:** manual next/prev currently ignores play mode (in Shuffle, the Next button
  plays the sequential neighbour, not a shuffled track). Routing skip through the navigator makes button-skip
  and auto-advance agree.
- **Future-proofs:** once everything is an `ITrackNavigator`, making modes a plugin extension point later is
  purely additive (see Deferred).

## The contract

```csharp
// Aurena.Core — public (out-of-assembly consumer: the Jukebox plugin implements it).
public readonly record struct PlaybackCursor(IReadOnlyList<ITrack> OrderedTracks, int CurrentIndex);

public interface ITrackNavigator
{
    // Peek WITHOUT consuming — drives gapless preload. Carries (track, index) so duplicate
    // track-ids stay disambiguated. Null => nothing to play that direction (e.g. queue dry, forward-only).
    NextTrackSelection? PeekNext(PlaybackCursor cursor);
    NextTrackSelection? PeekPrevious(PlaybackCursor cursor);

    // The engine committed the advance the last peek proposed — stateful navigators consume here.
    void OnAdvanced(PlaybackCursor cursor);

    // Playing collection changed / refreshed — drop collection-scoped state (shuffle queue + history).
    void OnCollectionChanged(PlaybackCursor cursor);
}
```

Notes:
- `NextTrackSelection` is already public in Core (today's `NextTrackProvider` returns it).
- Built-in navigators **use** the cursor; `JukeboxNavigator` **ignores** it (it has its own queue) — acceptable.

## Visibility (per CLAUDE.md)

- `ITrackNavigator`, `PlaybackCursor` → **public in `Aurena.Core`** (named consumer: Jukebox plugin).
- `LinearNavigator`, `ShuffleNavigator`, `RepeatNavigator` → **internal** to `Aurena.Audio`.
- `JukeboxNavigator` → **internal** to `Jukebox.Plugin`.

## Phases (executed together)

### Phase 1 — Extract the built-in navigators
- Add `ITrackNavigator` + `PlaybackCursor` to Core.
- `LinearNavigator` (the `Normal` mode): next = `+1` wrap, previous = `-1` wrap.
- `RepeatNavigator`: next = current, previous = current.
- `ShuffleNavigator` (owns its state + `_lock` + RNG, moved out of the service). **Model: materialized order +
  cursor**, NOT a forward-only queue — this is what enables correct `PeekPrevious` (D1). State is
  `List<int> _order` (a permutation = played history left of the cursor, upcoming right of it) + `int _position`.
  - `PeekNext` → `_order[_position + 1]`, extending with a fresh permutation only when the cursor is at the end
    (keeps peek idempotent; preserves today's endless shuffle).
  - `PeekPrevious` → `_position > 0 ? _order[_position - 1]` : `null`.
  - `OnAdvanced` → `_position++`.
  - `OnCollectionChanged` → clear + regenerate against the new collection.
  - **Correctness edges:** (a) on end-of-order regeneration, don't repeat the just-played track at the seam;
    (b) **external jump mid-shuffle** — when `_order[_position]` ≠ `cursor.CurrentIndex` (user clicked a track),
    re-anchor the cursor to that track; (c) optional history cap to bound growth.
- `AudioPlayService`:
  - delete `ComputeNextTrackIndex`, `PeekNextShuffleIndex`, `RepopulateShuffleQueue`, `_shuffleQueue`, `_shuffleLock`.
  - hold `_modeNavigator`; a small factory maps `TrackPlayMode` → navigator; the mode setter swaps it and
    publishes the existing `PreloadNextRequestedEvent`.
  - `SelectNext()` → `ActiveNavigator.PeekNext(cursor)`.
  - shuffle-clear sites (`MediaTrackChanged`, `OnPlayingCollectionRefreshed`) → `ActiveNavigator.OnCollectionChanged`.
  - transition-started dequeue → `ActiveNavigator.OnAdvanced`.

### Phase 2 — Unify the Jukebox override
- On `IAudioPlayService`: replace `NextTrackProvider` (Func) + `TrackAdvancedByProvider` (Action) with
  `SetNavigatorOverride(ITrackNavigator)` / `ClearNavigatorOverride()`; internally
  `ActiveNavigator => _overrideNavigator ?? _modeNavigator`.
- `JukeboxNavigator : ITrackNavigator`: `PeekNext` = today's `PeekNextJukeboxTrack`; `OnAdvanced` =
  `OnJukeboxTrackAdvanced`; `PeekPrevious` => `null` (forward-only); `OnCollectionChanged` => no-op.
- Collapse the ~4 duplicated "null both delegates" teardowns into a single `Deactivate()` that calls
  `ClearNavigatorOverride()`.
- **Unchanged:** `_expectedPlay` takeover-detection stays in `JukeboxService` (jukebox policy, not navigation).

### Phase 3 — Bidirectional + mode-aware manual skip
- Implement `PeekPrevious` on every navigator (Linear/Repeat trivial; Jukebox null; Shuffle per decision D1).
- Route `OnSkipRequested` through the navigator:
  `e.Forward ? ActiveNavigator.PeekNext(cursor) : ActiveNavigator.PeekPrevious(cursor)` — deletes the naive `±1`.
- Wire `IsSkipPreviousEnabled` so a navigator that returns `null` for previous disables the button
  (works with the existing `ShellMode.AllowSkipPrevious`, e.g. Jukebox).

## Decisions

- **D1 — Shuffle "previous" semantics. ✅ DECIDED: real back-history stack.** `ShuffleNavigator` keeps a history
  of the tracks actually played, separate from the forward queue, so `PeekPrevious` walks back the *heard* order
  (not `-1`, not a fresh random). Treated as a correctness feature, not a nicety.
  Note: this is *in-memory nav state*, distinct from the DB `PlaybackHistoryRecorder` audit trail — don't conflate.

### Still to confirm (my recommendation in **bold**)
- **D2 — Mode-aware manual skip.** Route the Next/Prev buttons through the navigator (fixes Next-button-ignores-
  shuffle). Alternative: keep skip as list-order navigation independent of mode.
  → **Recommend: yes, unify** — the current split is very likely an oversight, and unifying is nearly free once
  the abstraction exists.

## Deferred (explicit, with triggers — NOT built now)

- **Plugin-contributed navigators (modes as an extension point).** `ITrackNavigator` gains a stable `Key` +
  display metadata; host collects `IEnumerable<ITrackNavigator>` into a registry; mode persisted by key with
  graceful fallback to `Linear` when the owning plugin isn't shipped. **Trigger:** a *second* plugin wants to
  contribute a mode. (Today only Jukebox is external, injected imperatively — proportionate.)
- **Combinable modes** (shuffle + repeat-all together). Pre-existing `TrackPlayMode` limitation; out of scope.

## Regression checklist (must still hold after the change)

- Gapless preload (peek/commit stays two-phase).
- Duplicate track-ids disambiguated (`NextTrackSelection` carries the index).
- Shuffle clears on collection change **and** in-place refresh.
- Repeat loops the current track.
- Jukebox activation on first play + self-deactivation via `_expectedPlay` (external-play takeover).
- Persisted `TrackPlayMode` + transport toggle bindings.
- Thread-safety (shuffle lock now inside `ShuffleNavigator`).
- Forward-only Previous disabling (Jukebox → button disabled).

## Tests

- Per-navigator unit tests through the internal surface (no new `public`): seeded RNG for shuffle; assert
  peek-doesn't-consume, `OnAdvanced` consumes, `OnCollectionChanged` clears, `PeekPrevious` history (D1).
- Mode-aware manual-skip test (Next in Shuffle ≠ sequential neighbour).
- `JukeboxNavigator`: peek/advance/run-dry/previous-null.
- Full suite green before hand-back.

## Files (indicative)

- `Aurena.Core/Playback/ITrackNavigator.cs`, `PlaybackCursor.cs` (new)
- `Aurena.Audio/Playback/{Linear,Shuffle,Repeat}Navigator.cs` (new) + factory
- `Aurena.Audio/AudioPlayService.cs` (gut shuffle/mode logic; route skip; override API)
- `Aurena.Core/IAudioPlayService.cs` (override API replaces the delegate pair)
- `Plugins/Feature/Jukebox.Plugin/Jukebox/JukeboxNavigator.cs` (new) + `JukeboxService.cs` (use override API,
  collapse teardowns)
- `Aurena.UI/Common/PlayerTransport/PlayerTransportViewModel.cs` (previous-enabled wiring)
- test projects for Audio + Jukebox
