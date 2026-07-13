# Playback boundary — `TrackCollectionSnapshot` as the narrow waist

How the different collection types (Album, Playlist, Podcast, Retro, Jukebox) all drive a single
playback engine without any of them depending on the engine or on each other. The keystone is one
immutable boundary type — `TrackCollectionSnapshot` — that every collection producer projects onto.

> **One-line version:** N collection producers, one playback consumer, one narrow contract between
> them. Plugins publish *intent* ("play this collection at index N"); `AudioPlayService` owns *state*
> ("what's playing, what's next"). Divergence is impossible by construction because there is exactly
> one writer of playback state.

---

## The problem this solves

Every plugin models a "list of tracks" completely differently: an Album has ordered album tracks with
embedded file paths; a Playlist has persisted rows that may be path-less until resolved; a Retro
collection has subsongs filtered by a min-duration setting; a Podcast has feed episodes. If the audio
engine had to *understand* each of these, it would depend on every plugin — the exact coupling the
modular-monolith architecture forbids (`ReferenceOutputAssembly="false"`, no plugin→plugin refs).

The fix is a **uniform boundary type**. Each producer normalises its own representation down to one
immutable shape at the boundary; the engine speaks only that shape and never learns where a track
came from. Add a sixth kind of collection tomorrow and the engine doesn't change a line.

This is the *narrow-waist* / canonical-DTO pattern: everybody converts **into** the shared vocabulary
at the edge, and nobody downstream needs the producer's internal model.

---

## The single source of truth

**`AudioPlayService` (in `Aurena.Audio`) is the sole owner of playback state.** It holds:

- `PlayingTrackCollection` — the immutable `TrackCollectionSnapshot` currently playing.
- `_playingTrack` / `_playingTrackIndex` — the cursor position within it.
- the play mode (sequential / shuffle / repeat), the shuffle queue, and `ComputeNextTrackIndex()`.

Nothing else computes "what plays next." Every plugin UI is a **read-only projection** of this state.

### Ownership split (the bounded-context line)

- **A collection plugin owns the _what_** — the *composition* of the collection: add / remove /
  reorder / name / persist tracks, its own EF context and migrations, resolving path-less rows.
- **`AudioPlayService` owns the _where_** — the *cursor* moving through whatever collection it's
  handed: current track, next track, shuffle/repeat state.

Say it as "data ownership vs. process ownership over that data." The playlist is *not* "a dumb read
source" — it is intelligent about its own domain and deliberately dumb about playback.

---

## The two flows

There are two completely separate paths. Conflating them is the usual source of confusion.

### Path 1 — user picks something to play (the *start* path)

1. User clicks a row in any list VM (`PlaylistTrackListViewModel`, `TrackListViewModel` for albums,
   `RetroTrackListViewModel`, `PodcastDetailsViewModel`, the Remote Web handlers, the Assistant tools…).
2. The VM calls `IMemoryMessageBus.PublishTrackChange(collection, trackIndex)`
   (`Aurena.Core/MessageBus/PlaybackPublishExtensions.cs`).
3. `PublishTrackChange` **freezes** the live `TrackCollection` into an immutable
   `TrackCollectionSnapshot` and publishes `MediaEngineTrackChangedEvent(snapshot, index)`.
4. `AudioPlayService.MediaTrackChanged` adopts the snapshot as `PlayingTrackCollection`, loads that
   track, and preloads the next.

So a collection plugin is a **publisher of intent** — "start playing *this* collection at index N."
That is the only thing it does in the playback flow.

### Path 2 — a track ends and the engine auto-advances (the *advance* path)

This happens **entirely inside `AudioPlayService`** — no plugin is involved.

1. The engine reaches end-of-track (or a crossfade transition starts).
2. `AudioPlayService` computes the next track from its snapshot using the active play mode.
3. `CommitAdvanceTo(track)` sets `_playingTrack` / `_playingTrackIndex` and publishes the lightweight
   `TrackChangedEvent(PlayingTrackIndex)` — just the new integer index.

The playlist plugin never advances anything. (Grep the Playlists plugin for "advance"/"next" — zero
hits. That's by design, not omission.)

---

## How the UI reflects the current track

`TrackChangedEvent(int TrackIndex)` (`Aurena.Core/Events/Integration/`) is the "the playing index is
now N" notification. Subscribers:

- **`PlayerTransportViewModel`** (`Aurena.UI/Common/PlayerTransport/`) — the transport / now-playing bar.
- **`TrackDetailsViewModelBase`** (`Aurena.UI/TrackList/`) — the shared base every track-list VM
  derives from, so album / playlist / retro lists all highlight the current row through **one**
  mechanism. It subscribes via `SubscribeOnUi` (marshals the highlight write onto the UI thread — see
  `docs/ui-threading.md`).

`TrackChangedEvent(-1)` signals "nothing playing" (stop).

### The four-step cycle

```
UI publishes INTENT (collection + index)
        │  PublishTrackChange  →  MediaEngineTrackChangedEvent(snapshot, index)
        ▼
AudioPlayService FREEZES the collection, takes ownership of the cursor
        │  computes next index over its snapshot (play-mode logic it alone owns)
        ▼
AudioPlayService publishes STATE  →  TrackChangedEvent(index)
        ▼
UI highlights row N  (read-only projection)
```

One writer, snapshot-isolated, four steps.

---

## The consistency boundary

The engine advances over the **frozen snapshot**, not the live collection — it never reaches back into
the producing plugin. Two consequences:

1. **Isolation holds.** The audio service depends on no plugin; it could advance a collection whose
   producing plugin isn't even loaded. The plugin *pushes a frozen copy in*; there is no back-reference.
2. **Edits mid-play need a republish.** If the user reorders or deletes upcoming tracks while playing,
   the engine keeps using the frozen version until a new snapshot is pushed. That is what
   `PlayingCollectionRefreshedEvent(TrackCollectionSnapshot)` is for — it re-pushes the *contents* of
   the already-playing collection (same `CollectionId`) without reloading the current track, so the
   current track keeps going while shuffle / sequential advancement draws from the refreshed set.
   Published via `PublishCollectionRefresh`. It is neither a new play nor a seek.

---

## The extensibility seam — a plugin can decide "next" without breaking the single writer

`IAudioPlayService` exposes two hooks:

- `NextTrackProvider` (a `Func` the service calls to *peek* the next track), and
- `TrackAdvancedByProvider` (an `Action` callback fired when an advance commits).

The **Jukebox plugin** (`JukeboxService`) uses these to inject its own next-track logic. The important
property: even the plugin that *does* get to decide "next" does it **through a single hook funnelled
back into the one owner**, rather than mutating its own copy of playback state. The *decision* is
pluggable; the *state* stays single-owned. So centralising playback state is not a bottleneck for the
plugin model — the seam preserves the single-writer invariant instead of breaking it.

---

## `TrackCollectionSnapshot` does three architectural jobs at once

This is why it's the keystone — one type carries three concerns:

1. **Decoupling seam** — N producers → 1 consumer; producers don't know the engine, the engine
   doesn't know producers.
2. **Consistency boundary** — frozen at play-start; in-place edits require an explicit republish
   (`PlayingCollectionRefreshedEvent`).
3. **Integration-event legality** — it is the *only* sanctioned way to put a whole collection on the
   bus without violating "integration events carry no live aggregate / EF entity." The freeze is what
   makes a play-event a legal `IIntegrationEvent` (see the rule in `CLAUDE.md` and the doc comment on
   `MediaEngineTrackChangedEvent`).

---

## The events involved (all `IIntegrationEvent`, in `Aurena.Core/Events/Integration/`)

| Event | Payload | Meaning | Published via |
|---|---|---|---|
| `MediaEngineTrackChangedEvent` | `TrackCollectionSnapshot`, `NewTrackIndex` | *Start* playing a collection at an index (a new play) | `PublishTrackChange` (freezes) |
| `PlayingCollectionRefreshedEvent` | `TrackCollectionSnapshot` | Same collection id, contents changed in place; keep current track playing | `PublishCollectionRefresh` (freezes) |
| `TrackChangedEvent` | `int TrackIndex` | The playing index is now N (`-1` = nothing playing) | `AudioPlayService` directly |

---

## The transferable rule

> **When two modules must agree on a value, don't make them each compute it — give one module the
> state and make the others projections of it.** Producers hand over *intent* + an immutable snapshot;
> one owner holds the cursor; everyone else is told the answer. Divergence becomes impossible by
> construction rather than by discipline.
