# Retro library virtualization plan (HVSC-scale, ~58k tracks)

**Status:** PLANNED, not started. Self-contained so a fresh session can implement it.
**Goal:** Make `RetroFormats.Plugin` ingest and browse the full HVSC (≈58k SID subsongs across thousands of directories) with bounded memory and a responsive grid, by following the pattern `Album.Plugin` already uses. Along the way, extract the one genuinely-generic piece into shared `Aurena.UI` infrastructure under a **generic (non-Album) name** so future plugins reuse it.

---

## 1. Diagnosis — where the cost actually is

The retro grid **control** is already virtualized: `Library/RetroLibraryView.axaml` binds an `ItemsRepeater` + `UniformGridLayout` to `Collections`, and `Library/RetroTrackListView.axaml` uses a `ListBox` (container-virtualized). The bottleneck is the **data layer**, not the UI control:

1. **The whole library is loaded eagerly, with every track.** `RetroLibraryPluginViewModel.ReloadCollectionsAsync` (runs on init *and* on every `RetroLibraryLoadedEvent`) calls `RetroScanService.LoadAllCollectionsAsync`, which runs `RetroRepository.GetCollectionsWithTracksAsync` → `context.Collections.Include(c => c.Tracks)`. All ~58k `RetroTrack` entities are pulled into memory **and held permanently**, because each `RetroCollectionViewModel` keeps the full `RetroCollection` (with its `List<RetroTrack>`).
2. **Showing a count forces tracks to exist.** `RetroCollectionViewModel.TrackCount => Collection.Tracks.Count`.
3. **No streaming.** `ReloadCollectionsAsync` does `Collections.Clear()` then adds everything in one `_dispatcher.Post`, so the UI waits for the entire library to materialize.
4. **Collection = one directory.** `RetroScanService.GetOrCreateCollection` keys on the file's directory, so HVSC yields **thousands of collections**, most with tens of subsongs, a few large.

A collection = one directory, so HVSC ≈ thousands of *cheap summaries*, each opening to tens–hundreds (occasionally low-thousands) of tracks. That maps cleanly onto the album model: **stream track-less summaries into the grid; load a single collection's tracks on demand when it's opened.**

### How Album.Plugin already solved this (the pattern to copy)

- `Albums/VirtualizingAlbumCollection.cs` — an `IList` + `INotifyCollectionChanged` source that holds the ordered **models** (cheap summaries) and materializes a view model only when `ItemsRepeater` realizes that index, capped by a 512-entry LRU. Raises Add/Remove/Reset with **count-sized placeholder arrays** so the repeater never forces a VM to be built (the tricky, easy-to-get-wrong part).
- `Data/Repository/AlbumRepository.GetAllAlbumSummariesAsyncEnumerable(mode, descending)` — streams **track-less** album rows, ordered in the DB, via `IAsyncEnumerable`.
- `Albums/AlbumMediaLibrary.RequestItemsAsync` — on `MediaLibraryRequestItemsEvent`, streams summaries, batches them, and calls `FlushBatch` → publishes `AlbumsAddedEvent(batch, preSorted, isInitialBatch)`.
- `AlbumsPluginViewModel.AlbumsAdded` — first batch → `_albums.ResetTo(...)`, later batches → `_albums.AppendRange(...)`. No VMs created here; the collection makes them lazily.
- `AlbumGridItemViewModel` — the per-item VM, built lazily by the factory.
- On open, a single album is hydrated *with tracks* on demand (`GetAlbumByIdReadOnlyAsync`, `AsNoTracking`).
- `Album.Plugin.Tests/LargeLibrarySeeder.cs` — env-gated (`AURENA_SEED_COUNT`) synthetic seeder for measuring startup/RAM, bulk-insert with `AutoDetectChangesEnabled=false` + periodic `SaveChanges`/`ChangeTracker.Clear`.

---

## 2. Shared extraction (do this FIRST) — `VirtualizingItemsSource<TModel, TViewModel, TKey>`

`VirtualizingAlbumCollection` is hardcoded to `Album`, `AlbumGridItemViewModel`, `AlbumId`, but every line of its hard part (the `IList`/`INotifyCollectionChanged` + placeholder-array + LRU mechanics) is generic. Extract it under a **generic name** so albums and retro (and future plugins) share one implementation.

**New file:** `Aurena.UI/Common/VirtualizingItemsSource.cs` (Aurena.UI is already referenced by every plugin VM).

```csharp
// Data-virtualizing ItemsSource for an ItemsRepeater/ListBox: holds the full ordered list of cheap
// TModel summaries, materializes a TViewModel only when the control asks for that index, and caps
// resident view models with an LRU cache. Keeps VM count bounded (~viewport + cache) at any list size.
//
// Why IList + INotifyCollectionChanged (both non-generic): ItemsRepeater wraps the source in
// ItemsSourceView, stores an IList as-is, reads it by Count + indexer for the realized range, and THROWS
// if a source raises INotifyCollectionChanged without IList. The repeater only ever reads
// NewItems/OldItems.Count, so change notifications carry count-sized placeholder lists and never force a
// view model to be created.
internal sealed class VirtualizingItemsSource<TModel, TViewModel, TKey>
    : IList, INotifyCollectionChanged, INotifyPropertyChanged
    where TKey : notnull
    where TViewModel : class
{
    private const int MaxCachedViewModels = 512;

    private readonly Func<TModel, TViewModel> _factory;   // builds a VM from a model (lazy)
    private readonly Func<TModel, TKey> _keySelector;      // stable identity for index map + cache
    private readonly Action<TViewModel, TModel>? _updateModel; // refresh a cached VM in place on Upsert
    // ...same fields/methods as VirtualizingAlbumCollection, with Album->TModel, AlbumId->TKey,
    //    AlbumGridItemViewModel->TViewModel, and album.Id -> _keySelector(model).
    // Upsert's "existing" branch: if (_cache.TryGetValue(key, out var entry)) _updateModel?.Invoke(entry.ViewModel, model);
}
```

Port the body verbatim from `VirtualizingAlbumCollection.cs`, substituting the type parameters and routing identity through `_keySelector`. Keep `Items`, `ResetTo`, `AppendRange`, `Upsert` (returns bool "was new"), `Remove(TKey)`, `Reorder`, `TryGetCachedViewModel(TKey)`, `Count`, and the `Raise*` helpers.

**Retarget the album usage (no behaviour change):**
- Delete `Plugins/Album.Plugin/Albums/VirtualizingAlbumCollection.cs`.
- In `AlbumsPluginViewModel`, change the field to
  `VirtualizingItemsSource<Models.Album, AlbumGridItemViewModel, AlbumId>` constructed with
  `albumGridItemFactory`, `a => a.Id`, and `(vm, a) => vm.Album = a` (the in-place refresh that
  `Upsert` currently does via `entry.ViewModel.Album = album`).
- Update `Plugins/Album.Plugin.Tests/VirtualizingAlbumCollectionTests.cs` to target the generic type
  (same assertions; it already tests behaviour through the public surface).

**Why this is the only clean shared extraction:** the placeholder-array/IList contract is the hard, error-prone bit and is fully type-agnostic. See §6 for what is deliberately **not** shared.

---

## 3. Retro changes — port the album pattern

### 3a. Repository: stream track-less summaries + on-demand single-collection hydrate
**File:** `Plugins/RetroFormats.Plugin/Data/Repository/RetroRepository.cs`

> **Why a projection here, and why it differs from albums (deliberate):** Albums do *not* use a
> summary DTO — `GetAllAlbumSummariesAsyncEnumerable` returns the real `Album` entity with
> `Include(ArtistRef)` but **not** `Include(Tracks)`, i.e. a track-less entity. Retro can't copy that,
> because the retro grid tile shows a **per-collection track count** (albums show none); a track-less
> `RetroCollection` entity would report `Tracks.Count == 0`. A projection carries the count in one
> streaming query. It is also **safer**: a track-less entity that looks playable is the exact footgun
> behind the `unified_track_hydration_plan` regression (empty-`Tracks` albums broke web/jukebox/Subsonic).
> A distinct `RetroCollectionSummary` record has no `Tracks` member at all, so it cannot be mistaken for a
> playable collection — the on-demand hydrate (`GetCollectionWithTracksAsync`) returns the real entity.
> Alternative if exact album-parity is preferred: reuse `RetroCollection` track-less and drop the tile
> count (or fetch counts via a separate `GROUP BY CollectionId` query). Recommendation: keep the projection.

- New record (own file `Data/Models/RetroCollectionSummary.cs`, `internal sealed record`):
  `RetroCollectionSummary(RetroCollectionId Id, string Name, string? CustomName, string? CustomArtist, string? CustomYear, MediaPoolId? MediaPoolId, int TrackCount)`.
- New `IAsyncEnumerable<RetroCollectionSummary> GetAllCollectionSummariesAsyncEnumerable(int minDurationSeconds)`:
  project in the DB, **no track entities**, ordered by `Name` then `Id` (stable). `TrackCount` is a
  correlated count over `Tracks` with the same min-duration predicate the open path uses
  (`minDurationSeconds <= 0 || t.Duration == TimeSpan.Zero || t.Duration >= min`). Use `AsNoTracking` +
  `AsAsyncEnumerable`.
- New `Task<RetroCollection?> GetCollectionWithTracksAsync(RetroCollectionId id)`:
  `Collections.Include(c => c.Tracks).AsNoTracking().FirstOrDefaultAsync(c => c.Id == id)` — the single
  collection hydrated on open.
- Keep `GetCollectionsWithTracksAsync` only if something else needs it; otherwise delete it (it is the
  eager-everything query this plan removes — check refs first).

### 3b. Scan service: on-demand loaders replace load-everything
**File:** `Plugins/RetroFormats.Plugin/Scan/RetroScanService.cs`

- Replace `LoadAllCollectionsAsync` with `IAsyncEnumerable<RetroCollectionSummary> StreamCollectionSummariesAsync(int minSubsongDurationSeconds)` that simply forwards the repo enumerable (it needs no pool lookup — summaries carry no file paths).
- Add `Task<RetroCollection?> LoadCollectionWithTracksAsync(RetroCollectionId id, IReadOnlyDictionary<MediaPoolId, MediaPool> pools, int minSubsongDurationSeconds)` that does, for **one** collection, exactly what the old per-collection loop did: `GetCollectionWithTracksAsync`, rewrite each `track.FilePath = pool.ToAbsolute(...)`, order by `Index`/`SubsongIndex`, apply the min-duration filter. This is the open path.

### 3c. Hosted service: stream summaries on request (mirror `AlbumMediaLibrary.RequestItemsAsync`)
**File:** `Plugins/RetroFormats.Plugin/Library/RetroMediaLibrary.cs`

- Subscribe to `MediaLibraryRequestItemsEvent` (filter `e.Id == MediaLibraryIds.RetroMediaLibraryId`).
- New `RequestItemsAsync`: stream `StreamCollectionSummariesAsync`, batch (reuse album's `BatchRetrieveCount`, ~200), and publish a new **domain** event `RetroCollectionsAddedEvent(List<RetroCollectionSummary> Collections, bool IsInitialBatch)` per batch (first batch `IsInitialBatch=true`). New file `Library/RetroLibraryEvents.cs` already exists — add the record there as `internal sealed record ... : AppEvent, IDomainEvent`.
- Keep publishing `RetroLibraryLoadedEvent` after a scan completes, but it should now trigger a **re-request** (republish `MediaLibraryRequestItemsEvent`) rather than the old eager reload — or have the VM treat it as "reset + re-request". Pick one and keep it single-path.

### 3d. Grid VM: cheap summaries + virtualizing source + streamed batches
**File:** `Plugins/RetroFormats.Plugin/Library/RetroLibraryPluginViewModel.cs`

- Replace `ObservableCollection<RetroCollectionViewModel> Collections` with
  `VirtualizingItemsSource<RetroCollectionSummary, RetroCollectionViewModel, RetroCollectionId>` exposed
  as `public IList Collections => _collections;` (same as album's `IList Albums`). The XAML
  `ItemsRepeater ItemsSource="{CompiledBinding Collections}"` is unchanged.
- Inject a `Func<RetroCollectionSummary, RetroCollectionViewModel>` factory (register in `RegisterPlugin.cs`).
- `InitialiseAsync` → publish `MediaLibraryRequestItemsEvent(RetroMediaLibraryId)` (drop the direct
  `ReloadCollectionsAsync` call; the host streams summaries back).
- Handle `RetroCollectionsAddedEvent`: first batch → `_collections.ResetTo(...)`, else `AppendRange(...)`
  (mirror `AlbumsPluginViewModel.AlbumsAdded`, wrapped in the dispatcher `PostSafe` equivalent).
- `OpenCollection` becomes **async**: `LoadCollectionWithTracksAsync(summary.Id, pools, minDuration)`, build
  `RetroTrackCollection { CollectionId, Name, OrderedTracks = hydrated.Tracks.Cast<ITrack>().ToList(),
  SourceCollection = hydrated }`, publish `OpenCollectionEvent`. (The host then calls the detail VM's
  `ShowCollection` with a fully-hydrated `SourceCollection`, so `RetroTrackListViewModel` needs no change
  to its track-reading logic.)
- `CollectionCount`/labels read `_collections.Count`.

### 3e. Grid item VM: hold a summary, not the entity
**File:** `Plugins/RetroFormats.Plugin/Library/RetroCollectionViewModel.cs`

- Ctor takes `RetroCollectionSummary` (+ inject nothing heavy). `Name => Summary.CustomName ?? Summary.Name`,
  `TrackCount => Summary.TrackCount`, keep `SelectCommand`. `OpenCollection` in the parent now needs the
  summary's `Id`, so expose `public RetroCollectionId Id => Summary.Id`.

### 3f. Track list (open one collection) — measure first, optimize only if needed
**File:** `Plugins/RetroFormats.Plugin/Library/RetroTrackListViewModel.cs`

`ShowCollection` already reads tracks from the (now on-demand-hydrated) `SourceCollection`, so it works
unchanged. It *does* build a `RetroTrackItemViewModel` + 2 Rx subscriptions per track. For typical HVSC
directories (tens–hundreds) this is fine. **Only if** measurement shows a pathologically large single
directory hurts, apply the same `VirtualizingItemsSource` here over the grouped items — but the grouping
(`RetroFileGroupHeaderViewModel` interleaved with tracks) makes that non-trivial, so defer until proven.

---

## 4. Scan ingest at 58k (separate bottleneck — "consuming" the HVSC)

`RetroScanService.ScanFileAsync` does one `FindTrackAsync` DB round-trip **per subsong** and accumulates
all entities in one change tracker with a **single `SaveChangesAsync` at the very end**. At 58k that means
a huge tracked graph (slow `DetectChanges`) and one giant transaction. Mirror the seeder's technique:

- For a **first/empty scan**, skip the per-track `FindTrackAsync` SELECT (there is nothing to find) — only
  do the find-or-update path when the DB already has rows for that pool.
- Set `context.ChangeTracker.AutoDetectChangesEnabled = false` for the scan scope.
- `SaveChangesAsync` + `ChangeTracker.Clear()` **periodically** (e.g. every 500 files), not once at the end.
  (Re-fetch/re-cache the collection entities being touched after a clear, or stage collections separately.)

This is important for first ingest but is **separable** from the virtualization work — land §2–3 first
(they fix steady-state browse/RAM), then §4 (fixes scan time).

---

## 5. Measurement harness (so we can "see how well it handles it")

**New file:** `Plugins/RetroFormats.Plugin.Tests/LargeRetroLibrarySeeder.cs` — mirror
`Album.Plugin.Tests/LargeLibrarySeeder.cs`:
- Env-gated by `AURENA_RETRO_SEED_TRACKS` (no-op when unset).
- Seed N collections × M subsongs to roughly hit the target (HVSC ≈ 58k subsongs across ~a few thousand
  dirs; e.g. 4000 collections × ~14 subsongs). Bulk insert, `AutoDetectChangesEnabled=false`, batch 500.
- Write to `AURENA_RETRO_SEED_DB` or the real `RetroContext` DB so a launch picks it up.

**Two ways to validate:**
1. **Synthetic:** `AURENA_RETRO_SEED_TRACKS=58000 dotnet test --filter Seed_LargeRetroLibrary`, then launch
   the app, open the Retro tab, measure startup time, RAM (resident set), grid scroll smoothness, and
   open-collection latency.
2. **Real HVSC:** point a media pool at an unzipped HVSC `C64Music/` tree, run the retro scan (this exercises
   §4), then the same browse measurements.

Acceptance: grid appears within a couple of seconds and stays responsive; resident memory after browse is
bounded (summaries + ≤512 cached VMs), not proportional to 58k tracks; opening a collection is sub-second.

---

## 6. Deliberately NOT shared (keep it clean)

- **Per-plugin "items added" batch events stay per-plugin.** `AlbumsAddedEvent` and the new
  `RetroCollectionsAddedEvent` are `IDomainEvent`s carrying plugin-specific model/summary types and consumed
  only within their own assembly. A forced generic event would either leak a public shared type or smear the
  domain/integration rule (see `CLAUDE.md` Events). `MediaLibraryRequestItemsEvent` is *already* the shared,
  id-keyed request trigger — that's the right shared seam and needs no change.
- **No shared "streaming hosted-service" base class** yet. The request→stream→batch→flush loop is small and
  entangled with each plugin's repository/sort specifics; abstracting it now would be premature. Revisit only
  if a 3rd plugin (Playlists) copies it near-verbatim.

The single clean, high-value shared piece is `VirtualizingItemsSource<TModel, TViewModel, TKey>` (§2).

### 6.1 Alignment decision: retro projection vs album track-less entity — leave them different

The two grids use different read models, and that is **intentional, not drift**:
- **Albums** return the real `Album` entity track-less (`Include(ArtistRef)`, not `Tracks`).
- **Retro** uses a `RetroCollectionSummary` projection (§3a).

The projection is the **better pattern in isolation** — it is type-honest (no `Tracks` member to misread) and it eliminates the "partial entity masquerading as complete" bug class that already bit albums (`unified_track_hydration_plan`: track-less startup albums returned empty `Tracks`, breaking web/jukebox/Subsonic). The entity-reuse only saves a mapping layer, and that convenience is what created the hazard.

**But do NOT migrate albums to a projection as part of this work.** Three reasons:
1. **The album hazard already has a chosen, different fix.** `unified_track_hydration_plan` (approved, not started) solves it at the *consumer* boundary via an `ITrackStore.GetHydratedItemAsync` seam + `AsNoTracking` read-only hydrate. A projection migration would re-solve the same footgun a second, conflicting way.
2. **It's add-without-subtract churn across a wide surface** — the grid VM holds `Album`, the sort methods operate on `Album` models, and `AlbumAdded`/`AlbumUpdated`/`AlbumsAddedEvent` carry entities that `Upsert` refreshes in place. Reworking all of that for a benefit being delivered elsewhere is exactly the "a change that only adds is suspect" smell (`CLAUDE.md`).
3. **The grids legitimately need different shapes** — retro shows a per-tile track count (an aggregate); albums don't. Albums sort on artist-sortname/year/date-added; retro on name only. A single shared summary type would be a false abstraction.

**What IS aligned is the mechanism, not the read-model type:** `VirtualizingItemsSource<TModel, …>` is `TModel`-agnostic, so albums pass the entity and retro passes the projection, both reusing the hard virtualization machinery. Each plugin picks its read model from what its grid displays.

**Trigger to revisit albums → projection later:** if albums grow a per-tile aggregate (track count, total runtime), OR if the hydration-seam work shows the track-less entity still leaks into code that reads `.Tracks`. At that point the migration becomes *subtractive* (removes the partial-entity hazard for a concrete reason) rather than speculative. Until then, leave albums as-is.

---

## 7. Suggested commit sequence

1. Extract `VirtualizingItemsSource<,,>` into `Aurena.UI`; retarget `Album.Plugin` + its tests (pure refactor, all green).
2. Retro repo summary projection + on-demand single-collection hydrate (§3a/3b) with repo tests.
3. Retro hosted-service streaming + `RetroCollectionsAddedEvent` + grid VM/item VM port (§3c–3e).
4. `LargeRetroLibrarySeeder` + measure synthetic 58k; confirm bounded RAM/responsive grid (§5).
5. Batched scan ingest (§4); measure real HVSC scan.

## Key references
- Pattern source: `Plugins/Album.Plugin/Albums/{VirtualizingAlbumCollection,AlbumsPluginViewModel,AlbumGridItemViewModel}.cs`, `Albums/AlbumMediaLibrary.cs` (`RequestItemsAsync`/`FlushBatch`), `Data/Repository/AlbumRepository.cs` (`GetAllAlbumSummariesAsyncEnumerable`), `Album.Plugin.Tests/LargeLibrarySeeder.cs`.
- Retro targets: `Plugins/RetroFormats.Plugin/Library/{RetroLibraryPluginViewModel,RetroCollectionViewModel,RetroMediaLibrary,RetroTrackListViewModel,RetroLibraryView.axaml}.cs`, `Scan/RetroScanService.cs`, `Data/Repository/RetroRepository.cs`, `Data/Models/{RetroCollection,RetroTrack}.cs`.
- Shared trigger event: `Aurena.Core/Events/Integration/MediaLibraryRequestItemsEvent.cs`; ids in `Aurena.Core/MediaLibrary/MediaLibraryIds.cs` (`RetroMediaLibraryId` already exists).
- EF note: `RetroContext` has a `CompiledModels/` dir — the new `RetroCollectionSummary` is a **projection**, not a mapped entity, so it needs **no** migration or compiled-model change. (Confirm it's never added to a `DbSet`.)
