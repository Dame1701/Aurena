# Retro library search plan (match album search, kept separate)

**Status:** IMPLEMENTED 2026-06-16 (all 5 commits' worth of work; build clean, 766 solution tests green; app-verify pending). Self-contained so a fresh session can implement it.

**What landed:**
- `Aurena.Infrastructure/Search/LuceneTextIndex.cs` — generic string-id Lucene primitive (one index per instance). Album `SearchService` rewritten as a thin wrapper over two instances (behaviour unchanged, album tests green). 16 `LuceneTextIndexTests` in `Aurena.Tests`.
- `RetroFormats.Plugin/Search/RetroSearchService.cs` — two indexes `retro-collections/`+`retro-tracks/`, separate from album's `albums/`+`tracks/`. `RetroRepository.GetAllCollectionIdsAsync` / `GetCollectionSummariesByIdsAsync` / `GetTracksByIdsAsync`. 16 `RetroSearchServiceTests`.
- `RetroMediaLibrary.BuildIndexAsync` — resumable id-diff, awaited in `StartAsync` (splash-gated) + re-run after scan (background). `App.axaml.cs` splash text generalised "Indexing albums…" → "Indexing library…".
- Wiring: `RetroSearchEvents.cs` (request + 2 results events), `RetroLibraryPluginViewModel` (`SupportsSearch`/`PerformSearch`/`SearchResultsViewModel`), `RetroSearchResultsViewModel` + `RetroSearchResultsView` + DataTemplate, search handler in `RetroMediaLibrary`. `focusTrackId` honoured in `RetroTrackListViewModel.ShowCollection` (via new `ReassertSelection`). Shared `RetroCollectionLoader` (grid + search reuse the hydrate path). 5 `RetroSearchResultsViewModelTests`.

---

(original plan below)


**Goal:** Give `RetroFormats.Plugin` the same in-app search UX albums have — type in the host search box, get collection + track (subsong) results, click to open — now that the library is HVSC-scale (~58k subsongs) and impossible to browse by hand. Uses a Lucene index **kept fully separate from the album index** (separate directories, separate service, no cross-pollination of results).

---

## 1. How album search works today (the pattern to mirror)

The host owns the search box and the results pane; each search-capable plugin plugs in.

- **Base contract** (`Aurena.UI/MediaPluginViewModel.cs`): `bool SupportsSearch`, `ISearchResultsViewModel? SearchResultsViewModel`, `void PerformSearch(string)`. Albums override all three; retro currently returns `false`/`null`/no-op.
- **Host wiring** (`Aurena.App/Hosts/MediaPluginsHostViewModel.cs`): the search box text is throttled (300 ms) → `PerformSearch`, which sets `SelectedMediaBrowserView = SearchResults` and calls `SelectedMediaPlugin.PerformSearch(text)`. `ShowSearch = SelectedMediaPlugin.SupportsSearch` (the box only shows for search-capable plugins). The active plugin's `SearchResultsViewModel` is rendered in a host `ContentControl` (`MediaPluginsHostView.axaml:126`) via a **DataTemplate the plugin registers**. Clearing the box calls `SearchResultsViewModel.Clear()` and returns to the panels.
- **Album plugin VM** (`AlbumsPluginViewModel`): `PerformSearch` clears the grid and publishes `MediaLibrarySearchItemsEvent(AlbumMediaLibraryId, terms)`.
- **Library service** (`AlbumMediaLibrary.SearchItemsAsync`): on that event, queries the Lucene index (`SearchService.SearchAlbums` / `SearchTracks`), pairs hits with resident album summaries, loads matched track rows from the DB (bounded by result count), and publishes `AlbumSearchResultsEvent` + `TrackSearchResultsEvent`.
- **Results VM** (`SearchResultsViewModel : ISearchResultsViewModel`): subscribes to those two events, exposes an album picker + a track list; selecting a result publishes `OpenCollectionEvent(summary[, focusTrackId])`.
- **Lucene** (`Album.Plugin/Search/SearchService.cs`): two `FSDirectory` indexes under `AurenaPaths.SearchIndexDirectory` — `albums/` and `tracks/`. Per-field prefix + fuzzy `BooleanQuery` (StandardAnalyzer, lower-cased), `UpdateDocument`/`DeleteDocuments` keyed by an id term, `DirectoryReader.OpenIfChanged` to refresh after writes.
- **Index build** (`AlbumMediaLibrary.BuildIndexAsync`, awaited in `StartAsync`): a **resumable id-diff** — walk DB album ids in 500-chunks, `GetIndexedAlbumIds(candidates)` (fast term seeks, deleted-doc-aware) → index only the missing via `GetAlbumsByIdsWithTracksAsync` + `IndexAlbums` (tracks committed before the album doc so the album doc is a "fully indexed" marker), publishing `LibraryIndexingProgressEvent(current,total)` per chunk. The app splash (`App.axaml.cs:251`) shows "Indexing albums X% …". A complete index flies through (all seeks hit) → 100%, no re-index. New data also indexed inline during scan (`IndexAlbums(newAlbums)`).

Album search is covered by `SearchServiceQueryTests` + `SearchIndexResumeTests` + `SearchResultsViewModelTests`.

---

## 2. Decision — separate index, **shared Lucene primitive** (recommended)

The user's instinct is right: retro must have its **own** index — separate directories, its own service, retro queries never touch the album index and vice-versa. The only real question is whether to **duplicate** `SearchService` (~350 lines of Lucene plumbing) into retro, or **extract the generic core** and have both plugins use it.

**Recommendation: extract a generic `LuceneTextIndex` primitive into shared infra, then build retro on it** (and retarget album onto it as the first, all-green step — exactly the shape of the `VirtualizingItemsSource` extraction from the virtualization work).

Why:
- We now have **≥2 Lucene consumers** (album + retro). The repo's own rule (`CLAUDE.md`: extract genuinely-generic primitives; ≥2 modules sharing a contract ⇒ shared) points to extraction.
- `SearchService` is ~350 lines of *index-type-agnostic* plumbing (open/writer/reader/refresh, prefix+fuzzy `BooleanQuery`, upsert/delete-by-id-term, resumable id-diff) wrapped around album-specific config (which fields, two indexes, album events). Duplicating it copies the generic 90%.
- Separate index *directories* + separate service *instances* still fully isolate results — extraction does not weaken the "separate from albums" requirement.

Alternative (lower blast radius, accepted if you'd rather not touch working album search now): **duplicate** — copy `SearchService` to a retro-only `RetroSearchService` typed to retro entities, leave album untouched. Faster to land, ~350 lines duplicated, two copies to maintain. Pick this if the album-search refactor risk isn't worth it right now.

The rest of the plan is written for the **recommended (shared)** path; §A notes how it collapses to the duplicate path.

---

## 3. The shared primitive — `LuceneTextIndex`

**New file:** `Aurena.Infrastructure/Search/LuceneTextIndex.cs` (infra, not UI — it's storage; every plugin already references `Aurena.Infrastructure`). One instance = **one** Lucene index over one doc type. Deals in **strings** (callers convert their typed ids), so it has no dependency on any plugin's id types.

```csharp
public sealed class LuceneTextIndex : IDisposable
{
    public LuceneTextIndex(string indexRoot, string indexName);   // opens {indexRoot}/{indexName}

    // Upsert/delete keyed by the id term (idField is the StringField that stores the id verbatim).
    public void Upsert(string idField, string id, IReadOnlyList<LuceneField> fields);  // UpdateDocument
    public void Delete(string idField, string id);
    public void Commit();                                          // commit + refresh searcher

    // Prefix+fuzzy multi-field BooleanQuery (lower-cased, escaped), returns the stored fields of each
    // hit (so callers read back ids). max defaults to 20.
    public IReadOnlyList<IReadOnlyDictionary<string,string>> Search(
        string terms, IReadOnlyList<string> searchFields, int max = 20);

    // Resumable diff: which of these ids are already present (and live) in the index. One fast term
    // seek each, deleted-doc-aware. Drives the id-diff index build.
    public IReadOnlySet<string> GetIndexedIds(string idField, IReadOnlyCollection<string> candidates);
}

public readonly record struct LuceneField(string Name, string Value, bool Tokenized);
// Tokenized=true → TextField (analyzed, searchable); false → StringField (stored id/key, exact).
```

Body = `SearchService.cs` lifted verbatim, generalised to one index and string ids (the `_sync` lock, `CreateWriter` stale-lock clear, `OpenIfChanged` refresh, the prefix+fuzzy loop, `GetIndexedAlbumIds`'s term-seek logic). All the hard, easy-to-get-wrong Lucene bits live here once.

**Retarget album (do FIRST, all green — mirrors virtualization commit 1):** rewrite `Album.Plugin/Search/SearchService.cs` as a thin wrapper over **two** `LuceneTextIndex` (`albums`, `tracks`): `AddAlbumsToSearchIndex` → `_albumIndex.Upsert("AlbumId", id, [Name(tok), Artist(tok)])`; `SearchAlbums` → `_albumIndex.Search(terms, ["Name","Artist"]).Select(d => AlbumId.Parse(d["AlbumId"]))`; `GetIndexedAlbumIds` → `_albumIndex.GetIndexedIds("AlbumId", candidates.Select(id=>id.ToString()))` mapped back. `ISearchService` + all album behaviour unchanged; `SearchServiceQueryTests`/`SearchIndexResumeTests` must stay green (they test through the album surface). This *shrinks* album search.

---

## 4. Retro search service

**New file:** `RetroFormats.Plugin/Search/RetroSearchService.cs` — two `LuceneTextIndex`: `retro-collections/` and `retro-tracks/` under `AurenaPaths.SearchIndexDirectory` (distinct from album's `albums/`,`tracks/`). `internal sealed`, DI singleton.

Surface (typed to retro entities, mirrors `ISearchService`):
- `void IndexCollection(RetroCollection collectionWithTracks)` — upserts the collection doc (`CollectionId`, `Name` tok; include `CustomName`/`CustomArtist` tok if set) into `retro-collections`, and one doc per subsong (`TrackId`, `CollectionId`, `Name` tok, `Collection`=collection name tok) into `retro-tracks`. Commit tracks **before** the collection doc (same "fully-indexed marker" guarantee album relies on for resume).
- `void RemoveCollection(RetroCollectionId id, IEnumerable<TrackId> trackIds)` — delete-by-term from both.
- `List<RetroCollectionId> SearchCollections(string terms)` → `retro-collections`.
- `List<(TrackId, RetroCollectionId)> SearchTracks(string terms)` → `retro-tracks`.
- `IReadOnlySet<RetroCollectionId> GetIndexedCollectionIds(IReadOnlyCollection<RetroCollectionId> candidates)`.
- ctor `(string indexRoot)` overload for tests (temp dir), parameterless for DI — same pattern as `SearchService`.

Search fields: collections `["Name","CustomName","CustomArtist"]`; tracks `["Name","Collection"]`. (For HVSC the collection `Name` is the composer/tune directory leaf, and track `Name` is the subsong/tune title — both the things a user searches for.)

Register in `RegisterPlugin.cs`: `services.AddSingleton<RetroSearchService>()`.

---

## 5. Retro index build (resumable) + keeping it fresh

**Repo additions** (`RetroRepository`):
- `Task<List<RetroCollectionId>> GetAllCollectionIdsAsync(ct)` — cheap id projection (mirror `GetAllAlbumIdsAsync`).
- Reuse the existing `GetCollectionWithTracksAsync(id)` (added in the virtualization work) to load each collection-with-tracks for indexing.

**`RetroMediaLibrary.BuildIndexAsync(ct)`** (mirror `AlbumMediaLibrary.BuildIndexAsync`):
- `GetAllCollectionIdsAsync` → 500-chunks → `GetIndexedCollectionIds(chunk)` → for each missing id `GetCollectionWithTracksAsync(id)` + `RetroSearchService.IndexCollection`. Publish progress per chunk (see §6). Complete index ⇒ all seeks hit ⇒ fast no-op.
- **Awaited in `RetroMediaLibrary.StartAsync`** before publishing `RetroLibraryLoadedEvent` (so the existing 58k import gets indexed once, resumably, on first launch with the feature).
- **Re-run after a scan**: subscribe the build to scan completion (it already publishes `RetroLibraryLoadedEvent` / `RetroLibraryScanCompletedEvent`); the id-diff indexes only the newly-scanned collections. Run this one in the background (not splash-gated). *(Simpler than album's inline-during-scan indexing and reuses the one build path; acceptable because the grid already refreshes via the request flow and the diff is cheap.)*

This means no change to the scan hot path (Commit 5's batched ingest stays as-is) — indexing is driven entirely off the resumable diff.

---

## 6. Index-build progress / splash — DECISION NEEDED

The existing 58k import means the **first** launch with this feature does a full ~62k-doc build. Two options:

- **(A, recommended) Gate the splash like album.** Reuse `LibraryIndexingProgressEvent` from retro's `BuildIndexAsync`; hosted services start sequentially, so retro's build runs after album's and updates the same splash line. Requires generalising the splash text in `App.axaml.cs:251` from "Indexing albums …" to "Indexing library …" (one-line change). Normal launches stay instant (diff no-op); only the first post-import launch pays, with visible progress.
- **(B) Background build, no splash.** Retro search simply returns nothing until the first build finishes (a few seconds on first launch, instant thereafter). No `App` change. Slightly worse first-run UX.

Recommend **A** (matches album, best UX, tiny change).

---

## 7. Search wiring (events, VMs, view, host)

**Events** (`RetroFormats.Plugin/Library/RetroLibraryEvents.cs` or a new `Search/` folder — domain events, `internal`, `IDomainEvent`):
- `RetroLibrarySearchItemsEvent(MediaLibraryId Id, string SearchTerms) : AppEvent, IDomainEvent, IAppCommand` *(or reuse a shared search-request event — see note).* 
- `RetroCollectionSearchResultsEvent(List<RetroCollectionSummary> Collections)`.
- `RetroTrackSearchResultsEvent(List<RetroTrackSearchResult> Results)` where `RetroTrackSearchResult(RetroTrack Track, RetroCollectionSummary Collection)`.

> Note: `MediaLibrarySearchItemsEvent` currently lives in `Album.Plugin/Events` (internal to album). The host triggers search by calling `plugin.PerformSearch` directly (no shared event), so retro doesn't need album's event — give retro its own internal request event. (A future cleanup could promote a single `MediaLibrarySearchItemsEvent` to `Aurena.Core` integration events since both plugins now have one, but that's out of scope.)

**`RetroMediaLibrary`** — subscribe to `RetroLibrarySearchItemsEvent` (filter `RetroMediaLibraryId`):
- empty terms → publish empty results (clears pane).
- else `RetroSearchService.SearchCollections` → map ids to **resident** `RetroCollectionSummary`s (the grid already holds these via the virtualizing source… but the library service doesn't — see open question Q3) OR re-query summaries by id from the repo (bounded by ≤20 results). `SearchTracks` → load matched `RetroTrack` rows from the DB (bounded) + pair with their collection summary. Publish the two results events.

**Grid VM** (`RetroLibraryPluginViewModel`):
- `SupportsSearch => true`.
- `SearchResultsViewModel => _searchResultsViewModel` (inject a new `RetroSearchResultsViewModel`).
- `PerformSearch(terms)` → publish `RetroLibrarySearchItemsEvent(RetroMediaLibraryId, terms)`. (Optionally reset the grid like album does.)

**Results VM** (`RetroFormats.Plugin/Search/RetroSearchResultsViewModel.cs : ReactiveObject, ISearchResultsViewModel`): subscribe to the two results events; expose `ObservableCollection<RetroCollectionSearchResultViewModel> CollectionResults` + `ObservableCollection<RetroTrackSearchResultViewModel> TrackResults` + `HasCollectionResults`/`HasTrackResults`/`HasNoResults`. `Clear()` empties both (on the UI dispatcher). Selecting a collection result → hydrate via `RetroScanService.LoadCollectionWithTracksAsync` + publish `OpenCollectionEvent(trackCollection)`. Selecting a track result → same but `OpenCollectionEvent(trackCollection, focusTrackId)`. (Reuses the on-demand open path built in the virtualization work.)

**Results view** (`RetroFormats.Plugin/Search/RetroSearchResultsView.axaml`): mirror `Album.Plugin/Search/SearchResultsView.axaml` but simpler — retro collections have no artwork (chip icon), so a collection **list** (name + track count) over the album artwork picker, plus a track list (subsong name / collection / duration). Register in `RegisterPlugin.RegisterDataTemplates`: `RegisterTemplate(typeof(RetroSearchResultsViewModel), typeof(RetroSearchResultsView))`.

**focusTrackId gap:** `RetroTrackListViewModel.ShowCollection(collection, focusTrackId)` currently ignores `focusTrackId` (it selects `PlayingTrackIndex`). For "go to subsong" from a track result to actually highlight that subsong, wire `focusTrackId`: if non-null, set `SelectedItemIndex` to that track's list index instead of the playing index. Small, contained addition.

---

## 8. Tests
- `Aurena.Infrastructure.Tests` (or wherever infra is tested): `LuceneTextIndex` over a temp dir — upsert/search prefix+fuzzy, delete, `GetIndexedIds` resume semantics (mirror `SearchIndexResumeTests`).
- Album: existing `SearchServiceQueryTests`/`SearchIndexResumeTests`/`SearchResultsViewModelTests` must stay green after the retarget (this is the safety net for §3).
- Retro (`RetroFormats.Plugin.Tests`): `RetroSearchService` query/index/resume tests (temp index dir + in-memory `RetroContext` for the build), and a `RetroSearchResultsViewModel` test (results events → populated collections/tracks, `Clear`). The `BuildIndexAsync` id-diff can be tested against the in-memory context.

---

## 9. Suggested commit sequence
1. Extract `LuceneTextIndex` into `Aurena.Infrastructure/Search/`; retarget `Album.Plugin/Search/SearchService.cs` onto two instances; album tests green (pure refactor). *(Skip if duplicate path chosen — see §A.)*
2. `RetroSearchService` (two `LuceneTextIndex`) + `GetAllCollectionIdsAsync` repo method + service tests.
3. `RetroMediaLibrary.BuildIndexAsync` (resumable) awaited in `StartAsync` + re-run after scan + progress (per §6 decision).
4. Search wiring: events, `RetroLibraryPluginViewModel` (`SupportsSearch`/`PerformSearch`/`SearchResultsViewModel`), `RetroSearchResultsViewModel` + view + DataTemplate; `RetroMediaLibrary` search handler. `focusTrackId` in `RetroTrackListViewModel.ShowCollection`.
5. Verify: launch, confirm search box appears on the Retro tab, collection + subsong results, click-to-open (and click-to-subsong focuses), first-launch index build shows progress.

---

## §A. If the duplicate path is chosen instead
Drop commit 1. In commit 2, copy `Album.Plugin/Search/SearchService.cs` → `RetroFormats.Plugin/Search/RetroSearchService.cs`, retype to retro entities, two indexes `retro-collections`/`retro-tracks`. Everything else (commits 3–5) is identical. Cost: ~350 duplicated lines, two copies of the Lucene plumbing to maintain; benefit: zero risk to working album search.

---

## Decisions (locked 2026-06-16)
- **Q1 — Shared primitive.** ✅ Extract `LuceneTextIndex` into `Aurena.Infrastructure/Search/`, retarget album onto it first (commit 1), then build retro on it. (Duplicate path §A dropped.)
- **Q2 — Gate the splash with progress.** ✅ Retro `BuildIndexAsync` reuses `LibraryIndexingProgressEvent`; generalise `App.axaml.cs:251` text "Indexing albums …" → "Indexing library …". (Option A.)
- **Q3 — Result→summary via repo.** ✅ Add `RetroRepository.GetCollectionSummariesByIdsAsync(ids)`; the search handler re-queries the ≤20 matched summaries by id (service stays self-contained, doesn't reach into the grid VM).
- **Q4 — focusTrackId.** ✅ Include the `RetroTrackListViewModel.ShowCollection` change so a subsong result selects the right row.

## Key references
- Album pattern: `Plugins/Album.Plugin/Search/{SearchService,ISearchService,SearchResultsViewModel,TrackSearchResultViewModel,AlbumSearchResultsEvent,TrackSearchResultsEvent}.cs`, `Albums/AlbumMediaLibrary.cs` (`SearchItemsAsync`/`BuildIndexAsync`/`IndexAlbums`), `Events/MediaLibrarySearchItemsEvent.cs`.
- Host: `Aurena.App/Hosts/MediaPluginsHostViewModel.cs` (`PerformSearch`, `ShowSearch`, `SearchResultsViewModel`), `MediaPluginsHostView.axaml:126`, `Aurena.UI/MediaPluginViewModel.cs`, `Aurena.UI/ISearchResultsViewModel.cs`.
- Index/splash: `Aurena.Core/AurenaPaths.cs` (`SearchIndexDirectory`), `Aurena.Core/Events/Integration/LibraryIndexingProgressEvent.cs`, `Aurena.App/App.axaml.cs:251`.
- Retro targets: `Plugins/RetroFormats.Plugin/Library/{RetroLibraryPluginViewModel,RetroMediaLibrary,RetroTrackListViewModel,RetroLibraryEvents}.cs`, `Data/Repository/RetroRepository.cs`, `RegisterPlugin.cs`, `Data/Models/{RetroCollection,RetroCollectionSummary,RetroTrack}.cs`.
