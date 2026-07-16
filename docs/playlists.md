# Playlists — Technical Overview

This document describes how the Playlists feature works end to end: the two kinds of
playlist, how they are stored, how they interact with the track-owning plugins, and —
most importantly — the measures taken for eventual consistency and the behaviour when a
data commit fails.

It is written against the code in `Playlists.Plugin` (incl. its `SmartPlaylists/`),
and the supplier code in `Plugins/Feature/Album.Plugin/Tracks`.

---

## 1. The two kinds of playlist

A `Playlist` (`Playlists.Plugin/Data/Models/Playlist.cs`) is one of two things, distinguished by a
single nullable column, `DefinitionJson`:

| Kind | `DefinitionJson` | Tracks come from | Persisted track rows? |
|------|------------------|------------------|-----------------------|
| **Manual** | `null` | Stored `PlaylistTrack` rows, ordered by `Index` | Yes |
| **Smart**  | non-null | A query (`SmartPlaylistDefinition`) re-run against the facet read model | No — computed on every load/refresh |

`IsSmart => DefinitionJson is not null`. There is also a third, transient flavour:
**built-in smart playlists** (`IsBuiltIn`), which are code-defined smart playlists
(e.g. *Recently Added*, *Never Played*, *Top Rated*, *Forgotten Favourites*) that are
**never persisted** — they are re-created and re-evaluated on every load.

Every playlist carries a `Version` GUID, the optimistic-concurrency token (see §6).

---

## 2. Component map

```
                        ┌─────────────────────────────────────────────────────────┐
                        │                    Host DI container                    │
                        │  (one container shared by host + all plugins)           │
                        └─────────────────────────────────────────────────────────┘

  Track-owning plugins                Playlists.Plugin                 Aurena.Infrastructure
  (suppliers)                         (this feature)                   (shared read model)

  AlbumTrackIndexer  ──push facts──►  PlaylistMediaLibrary  ──query──►  SmartPlaylistEngine
  (IHostedService)        │           (IHostedService,                  (ISmartPlaylistEngine,
        │                 │            ISmartPlaylistRefresher)           in Playlists.Plugin)
        ▼                 │                  │   │                            │ reads via
  ITrackIndex ────────────┘                  │   │                            ▼ ITrackFacetReader
  (write seam,                               │   │                     AurenaContext
   TrackIndexService in                      │   │                     Idx_TrackFacet
   Aurena.Infrastructure)                    │   │                     Idx_TrackGenre
                                             │   │                     Idx_TrackPlayHistory
  AlbumTrackSource   ◄──resolve FilePath──   │   │                     Aud_TrackRating
  (ITrackSource)        at playback only     │   │                     PlaybackHistoryRecorder
                                             ▼   ▼                     (play-history write site)
                                   PlaylistRepository      PlaylistsEditorViewModel
                                   (stage-only)            PlaylistsViewModel (grid)
                                        │                  PlaylistTrackListViewModel
                                        ▼
                                   PlaylistContext (Pls_Playlist, Pls_PlaylistTrack)
                                   committed via IUnitOfWork<PlaylistContext>
```

Key registrations (`PlaylistsRegistration.AddPlaylists`):

- `PlaylistContext` + `IUnitOfWork<PlaylistContext>` + scoped `PlaylistRepository`.
- `PlaylistMediaLibrary` registered **once** and surfaced under three faces:
  `IHostedService` (startup/migrations), `ISmartPlaylistRefresher` (re-run a smart query),
  and as the in-memory media library that answers load requests.
- `IPlaylistSource` and `IRemoteSearchProvider` for the embedded server / remote UI.

`PlaylistMediaLibrary`, `PlaylistSource` and `PlaylistsEditorViewModel` each take
`IEnumerable<ITrackSource>` and index it by `SourceId` — that is the only coupling to the
track-owning plugins, and it is through Core interfaces only.

---

## 3. Storage decisions

### 3.1 Per-plugin context on one shared SQLite file

Playlists own their own EF Core context, `PlaylistContext`, with two tables:

- **`Pls_Playlist`** — `Id` (PK, `PlaylistId`, never auto-generated), `Name`, `Version`
  (concurrency token), `DefinitionJson` (smart query, nullable), `ArtworkPath` (nullable).
- **`Pls_PlaylistTrack`** — `Id` (PK, `PlaylistTrackId`), `SourceId`, `TrackId`, `Index`,
  plus the **denormalised display columns** `Name`, `ArtistName`, `AlbumName`,
  `DurationTicks`, `TrackNumber`. Cascade-deletes with its parent playlist. Has an index on
  `TrackId` (so cross-playlist track removal is a seek, not a scan).

This context lives on the **same SQLite file** as every other plugin context and the shared
`AurenaContext`, but they are **separate EF contexts with separate change trackers and
separate migrations-history tables**. There are **no foreign keys across contexts**. The link
from a `PlaylistTrack` to the track it points at is a **soft `(SourceId, TrackId)` pair** — a
string source id naming the owning plugin (`"album"`, `"retro"`, `"podcast"`) and that
plugin's own string track id. This is the deliberate architectural choice for the whole app:
plugins stay decoupled, and the design ports to Postgres later.

> The migrations-history table is `__PlaylistMigrationsHistory`. Playlists used to ship as a
> plugin, so `PlaylistMigrationsHistory.RenameLegacyTableAsync` renames the old
> `__PlaylistPluginMigrationsHistory` table once, idempotently, **before** `MigrateAsync`
> (EF reads the history table before applying migrations, so the rename can't live in a
> migration).

### 3.2 Why the display columns are denormalised onto the track row

A `PlaylistTrack` does **not** store a `FilePath`, but it **does** store `Name`, `ArtistName`,
`AlbumName`, `DurationTicks` and `TrackNumber`. This is a deliberate split:

- **Display facts are denormalised** so the grid, the editor list and the remote/Subsonic
  views can render a playlist **without resolving any track against its owning plugin**.
  Opening a playlist touches no album data.
- **`FilePath` is *not* stored** — it is resolved **lazily, one track ahead, at the
  load/preroll boundary** (see §5). A file can move on disk; the path must be live, so it is
  never cached in the DB.

The columns are written when a track is added (from the resolved track, via
`PlaylistTrack.Describing` / `ApplyDisplay`) and kept fresh by `PlaylistMediaLibrary` when the
source changes (e.g. an album rename).

### 3.3 The facet read model (where smart playlists actually query)

Smart playlists never query the plugin databases. They query a **conformed read model** owned
by the shared `AurenaContext` (the kernel DbContext in `Aurena.Infrastructure`):

- **`Idx_TrackFacet`** — one row per track: `(SourceId, TrackId)` key plus `Name`, `AlbumName`,
  `ArtistName`, `ArtistId`, `DurationTicks`, `DateAddedUtc`, `TrackType`. No `Rating` column —
  rating is joined from `Aud_TrackRating` at query time (both live in `AurenaContext`).
- **`Idx_TrackGenre`** — multi-valued genre rows keyed by `(SourceId, TrackId)`.
- **`Idx_TrackPlayHistory`** — play count / last-played, keyed the same way.
- **`Aud_TrackRating`** — star ratings, keyed the same way (shared cross-cutting table).

These four tables are joined by **soft `(SourceId, TrackId)` keys**, never FKs, exactly like
the playlist↔track link. This is what lets *any* source contribute facets without owning a
schema, and lets the query engine run one SQL statement across ratings/plays/genres that the
plugins each populate independently.

The engine (in `Playlists.Plugin`) reaches these kernel-owned tables through the **read seam
`ITrackFacetReader`** (`Aurena.Core/TrackIndex/ITrackFacetReader.cs`): it hands back
`AsNoTracking` `IQueryable`s (`Tracks` / `Genres` / `Plays` / `Ratings`) inside a kernel scope,
and the engine composes its predicate, sort and projection over them — the predicate-compilation
stays on the Playlists side, the context stays internal to the kernel.

---

## 4. Plugin interactions — the supplier/consumer seams

There are exactly two Core seams between Playlists and the track-owning plugins, both keyed by
`(SourceId, TrackId)`:

### 4.1 Write seam — `ITrackIndex` (supplier push)

`Aurena.Core/TrackIndex/ITrackIndex.cs`. Track-owning plugins **push** conformed
`TrackFacets` into the index; the index **never reads back** into a plugin context. This is a
supplier-push anti-corruption boundary: the mapping from the plugin's rich model down to the
small, stable `TrackFacets` record lives **on the supplier side**, so `AurenaContext` never
sees an `AlbumTrack`.

For Album (`AlbumTrackIndexer`, an `IHostedService`):

- On `AlbumAddedEvent` / `AlbumUpdatedEvent` → upsert that album's facets.
- On `TracksRemovedEvent` → remove those rows from the index.
- On `MediaLibraryScanCompletedEvent` → **full reconcile** (re-project the whole library;
  idempotent upserts).
- On startup, if `CountAsync(sourceId) == 0` → one-time **back-fill** for a library that
  pre-dates the index. Runs on a background task so it never blocks host startup.

`TrackIndexService` (the `ITrackIndex` impl) batches by source, loads existing index + genre
rows in one query each, and reconciles genres by **difference** (an unchanged genre set
produces no writes).

### 4.2 Read seam — `ITrackSource` (resolve for playback)

`Aurena.Core/Abstractions/ITrackSource.cs`. Each track-owning plugin exposes an `ITrackSource`
(`AlbumTrackSource`, `RetroTrackSource`, `PodcastTrackSource`). It resolves a `(SourceId,
TrackId)` back to a playable `ITrack` (with a live `FilePath`). `ResolveManyAsync` is a batched
default-interface-method override so building a large list is one query, not N.

Playlists consume `ITrackSource` in three places: `AudioPlayService` (lazy path at playback),
`PlaylistSource` (resolve added song ids), and the background back-fill of legacy
display columns.

---

## 5. The read/playback path (no up-front resolution)

Opening a playlist is intentionally cheap — it resolves **no** tracks:

1. The editor publishes `MediaLibraryRequestItemsEvent(PlaylistMediaLibraryId)`.
2. `PlaylistMediaLibrary.RequestItemsAsync` streams playlists from the repository in batches
   of 10 (`GetAllPlaylistsAsyncEnumerable`, ordered by name, `AsNoTracking`), publishing
   `PlaylistsAddedEvent` per batch so the grid fills progressively.
3. For each smart playlist, `MaterializeSmartPlaylistAsync` runs its query and fills transient
   `PlaylistTrack` rows; manual playlists render straight from their stored columns.
4. Built-in smart playlists are evaluated and appended last.

Each new request **supersedes** the previous one: `RequestItemsAsync` swaps in a fresh
`CancellationTokenSource` via `Interlocked.Exchange` and cancels the old one, so an in-flight
load yields the moment a newer request arrives (`OperationCanceledException` is swallowed
silently).

**File paths are resolved lazily, one track ahead, in `AudioPlayService`:**

- A `PlaylistRowTrack` (the playable projection of a `PlaylistTrack`) exposes display facts
  straight from the columns and an **empty `FilePath`** for any row loaded from the DB or
  produced by a smart query.
- `AudioPlayService.EnsurePlayableAsync` is called at the load/preroll boundary, *after* the
  play mode has chosen the track (so it is mode-agnostic — works for shuffle, repeat, jukebox).
  A track that already has a path (album tracks, rows added this session) is returned
  unchanged; a path-less row is resolved through its `ITrackSource`.
- **Resolution failure degrades gracefully**: it falls back to the original track and logs a
  warning, so a transient source error means "this one track won't play", not a faulted
  transition.

---

## 6. Eventual consistency & commit-failure handling

This is the core of the design. There are several independent writers and several independent
contexts on one file, so consistency is *coordinated*, not *transactional across contexts*.

### 6.1 Serialised mutations via the message bus (the concurrency guard)

All desktop playlist mutations go through events handled by `PlaylistMediaLibrary`:
`AddPlaylistEvent`, `SavePlaylistEvent`, `RemovePlaylistEvent`, `TracksRemovedEvent`,
`PlaylistChangedExternallyEvent`. These are registered with `SubscribeAsync`, so the bus runs
them on **this subscriber's serial FIFO queue**: one handler completes before the next starts,
in publish order.

That ordering **is** the concurrency guard for the *handlers* — it stops two mutations of the
same playlist from racing (e.g. a read-modify-write in `SavePlaylistAsync` clobbering a
concurrent edit). Because of this, the handlers must stay `await`-able and must **not** offload
to `Task.Run` (doing so would break the serialisation). This is called out explicitly in the
code.

The ordering guarantee only covers state that stays *on* the lane, so the mutable `Playlist`
entity never leaves it: the in-memory cache holds immutable **`PlaylistSnapshot`s** (frozen on the
lane at each write site), the read accessors (`GetPlaylist`, `SearchPlaylists`) hand out those
frozen values, and edits arrive as immutable **`PlaylistWrite`** command payloads that a handler
hydrates into a throwaway `Playlist` on the lane. That is what lets the remote search provider
read the cache from a Kestrel thread while the desktop refreshes a smart playlist, with no lock
and no tear — the mutable entity the two would otherwise share simply doesn't exist off the lane.
See `docs/message-bus-deep-dive.md` §3, "The limit".

### 6.2 Stage-only repository + single Unit-of-Work commit

`PlaylistRepository` write methods (`AddOrUpdateAsync`, `DeletePlaylistAsync`,
`RemoveTracksFromAllPlaylistsAsync`) **stage only** — they never call `SaveChanges`. The caller
that owns the scope commits exactly once via `IUnitOfWork<PlaylistContext>.SaveChangesAsync()`.
This is the project-wide convention: repositories don't choose the transaction boundary; the
scope owner does. The `UnitOfWork<TContext>` resolves the *same* scoped `DbContext` the
repository uses, so staged changes and the commit share one change tracker → one SQLite
transaction per logical operation.

So a single playlist save (row + all its track rows + version bump) is **atomic within the
PlaylistContext**: it all commits or none of it does.

### 6.3 Optimistic concurrency on save

`Playlist.Version` is configured as an EF concurrency token (`IsConcurrencyToken`). The token
travels on the immutable boundary types — carried on the `PlaylistSnapshot` a view reads and
round-tripped back on the `PlaylistWrite` command it publishes (and through MessagePack/remote
serialisation) — so a save can tell whether another writer changed the row since this copy was
read. The lane hydrates the `PlaylistWrite` into a `Playlist` and calls `AddOrUpdateAsync`, which:

- Re-reads the existing row (with its tracks) to diff.
- Sets the EF `OriginalValue` of `Version` to **the version the caller loaded** (carried on the
  incoming payload), *not* the row just re-read — otherwise a write that landed between our
  read and save would go undetected.
- Stamps a fresh `Version` GUID on success and writes it back onto the caller's in-memory copy.
- A caller supplying `Guid.Empty` **opts out** of the check (last-write-wins) rather than always
  conflicting against the row — used by writers that don't carry a snapshot.

When `SaveChangesAsync` throws **`DbUpdateConcurrencyException`** (another writer won):

- The store wins. `SavePlaylistAsync` catches it, logs a warning, and calls
  `ReloadPlaylistAsync` — which reloads the current DB row, re-materialises a smart query if
  needed, updates the cache, and publishes `PlaylistUpdatedEvent` so open views reconcile to
  the saved state and **adopt the current version as their new snapshot**.
- `PlaylistUpdatedEvent` is a *notification*, not a save trigger, so this refresh does **not**
  loop back into another save.

### 6.4 General commit-failure handling

Every handler in `PlaylistMediaLibrary` wraps its scope + stage + commit in `try/catch`:

- A generic `Exception` on add/save/remove is **logged and swallowed** — the failed unit of
  work simply didn't commit (atomic, so nothing partial landed), the in-memory cache is not
  mutated past the failure point, and the app stays up. The user's data is consistent because
  the stage-only + single-commit design means a failed `SaveChanges` leaves the DB exactly as
  it was.
- Smart-playlist evaluation failure is contained: `MaterializeSmartPlaylistAsync` catches,
  logs, and yields an **empty track list** rather than breaking the whole load. One bad query
  can't stop the grid from loading.

### 6.5 Cross-context consistency: the index is *eventually* consistent

The facet index (`AurenaContext`) and the playlist tables (`PlaylistContext`) are **separate
contexts** — there is no distributed transaction between "a track changed" and "the index
reflects it". Consistency is reached by **idempotent, retried pushes**:

- Live edits push via events. A scan-completed full **reconcile** re-projects everything
  (idempotent upserts), so even missed events self-heal on the next scan.
- **Durable retry queue.** If an index push fails (live or in a reconcile batch),
  `AlbumTrackIndexer` enqueues the album id into the generic durable retry queue
  (`IRetryQueue`, kind `"AlbumIndex"`). `AlbumIndexRetryHandler` later re-fetches the album's
  current state and re-pushes — idempotent, so re-running is safe. A throw means "retry later";
  returning means "done, remove the entry". A genuinely bad album keeps failing until it parks
  at the attempt cap, but **one bad album never stops the rest of the library from indexing**
  (batches are album-aligned and the reconcile loop continues on failure).
- **Index removal is transactional within `AurenaContext`.** `TrackIndexService.RemoveAsync`
  deletes index rows and genre rows in two `ExecuteDelete` statements (each runs immediately,
  outside the change tracker) wrapped in **one explicit `BeginTransaction`/`Commit`**, so a
  crash between them can't leave orphan genre rows.

So a freshly edited album may briefly not be reflected in a smart playlist's results until the
push (or its retry, or the next reconcile) lands — that is the *eventual* part, and it is
bounded by the retry queue and the scan reconcile.

### 6.6 External writers (Subsonic / remote) and cache reconciliation

The embedded Subsonic server writes playlists **directly** through `PlaylistSource`
(stage-only repo + `IUnitOfWork` commit, same as desktop) — but it bypasses the in-memory
cache in `PlaylistMediaLibrary`. To reconcile, after each write it publishes
`PlaylistChangedExternallyEvent(id)`. `PlaylistMediaLibrary.OnPlaylistChangedExternallyAsync`
reloads that row, which:

- Updates the cache and any open views, and
- **Re-stamps the in-memory copy's concurrency version** — turning what would otherwise surface
  as a *conflict on the next desktop save* into a silent refresh.

A row that disappeared (external delete) is detected on reload and published as
`PlaylistRemovedEvent`; a row never seen before (external create) is announced with
`PlaylistsAddedEvent` (plural) rather than `PlaylistAddedEvent` — deliberately, so a create
from another client doesn't hijack the desktop's current selection.

### 6.7 Orphan cleanup when tracks are deleted

When a track is removed from the library, a `TracksRemovedEvent` fires.
`PlaylistMediaLibrary.OnTracksRemovedAsync` calls
`PlaylistRepository.RemoveTracksFromAllPlaylistsAsync`, which:

- Finds the affected playlist ids cheaply (ids only, no full hydration),
- Stages a set-based delete of the matching `Pls_PlaylistTrack` rows (a seek via the `TrackId`
  index), commits once, then
- Reloads and republishes each affected playlist so open views update.

Smart playlists store no rows, so they are naturally excluded — they simply stop matching the
removed track on their next evaluation.

### 6.8 Legacy display-column back-fill

On startup `PlaylistMediaLibrary` runs (on a background task, never blocking startup) a
one-time back-fill: `GetPlaylistsNeedingDisplayBackfillAsync` finds manual playlists whose rows
have empty `Name` columns (created before denormalisation existed), resolves them through their
`ITrackSource`, writes the columns, and commits once. It is **idempotent** — once filled, a
playlist is no longer returned by the query, so it is a no-op on every subsequent start.

---

## 7. Smart-playlist query execution

`SmartPlaylistDefinition` (`Playlists.Plugin/SmartPlaylists/QueryModel.cs`) is a serialisable tree:
a `RuleGroup` (AND/OR, arbitrarily nestable) of `Rule`s (`Property` `Operator` `Value`), plus
`Sorts` and an optional `MaxTracks`. It is `[JsonPolymorphic]` so it round-trips through
`System.Text.Json` — that JSON is exactly what is stored in `Pls_Playlist.DefinitionJson` and
what travels over the remote API.

`SmartPlaylistEngine` (`Playlists.Plugin/SmartPlaylists`) executes a definition as **one
SQL query** over the facet read model (through `ITrackFacetReader`):

1. `SmartPlaylistValidator` checks the definition (value types match property data types, etc.);
   an invalid definition throws before any query runs.
2. `QueryTranslator` walks the `RuleGroup` into a single EF-translatable predicate over
   `TrackFacetRow`. Cross-cutting facets (rating, play count, last-played, genre) are
   **correlated subqueries** over their own tables, so the whole thing stays one SQL statement
   with no client-side evaluation. **Relative dates** (e.g. "within last 30 days") resolve
   against a supplied `now`, so a saved definition re-runs with a **moving window**.
3. The index is LEFT-JOINed to ratings and play history for the projection, sorted, and
   limited.
4. Sorting always finishes on the primary key (`SourceId`, then `TrackId`) so a `Take` over a
   non-unique sort is **deterministic run to run**.
5. A hard ceiling of **10,000 rows** is applied even when `MaxTracks` is unset, so a broad
   definition can't build an unbounded set into memory on every open. `CountAsync` ignores the
   limit so the editor preview can report "showing first N of M".

The engine returns lightweight `SmartTrackRow`s (keys + display facts). Resolution to a
playable track with a `FilePath` happens later, through `ITrackSource`, exactly like a manual
row — so smart and manual playlists share the same playback path.

---

## 8. Summary of the guarantees

- **Within a context:** every logical write is atomic (stage-only repo + one `IUnitOfWork`
  commit → one SQLite transaction). A commit failure leaves the DB untouched and is logged, not
  fatal.
- **Within the desktop process:** playlist mutations are serialised by the message bus's
  per-subscriber FIFO queue, so cache read-modify-writes don't race.
- **Concurrent writers (desktop vs. desktop, desktop vs. Subsonic):** guarded by the
  `Version` optimistic-concurrency token; the store wins on conflict and open views reload and
  re-snapshot. External writers additionally publish `PlaylistChangedExternallyEvent` to keep
  the in-memory cache and version in step.
- **Across contexts (playlist tables vs. facet index):** *eventual* consistency via idempotent
  pushes, a scan-completed full reconcile, and a durable per-item retry queue. The index is
  never read transactionally with the source; missed updates self-heal.
- **On disk vs. DB (`FilePath`):** never cached — resolved lazily one track ahead at playback,
  with graceful per-track fallback on failure.
