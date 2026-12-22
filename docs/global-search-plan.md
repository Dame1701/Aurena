# Global search — design & phased plan

Status: **Global search is LIVE and the old per-tab search is fully removed** (branch `feature/
CentraliseSearch`, verified working in-app). Header box = global library search across all tabs; Podcasts
tab has its own labelled discovery search. Phases 1–3 (incl. 3c-iii cleanup) DONE.
Collection-badge decision made (2026-08-05, Damien): **kind label** — a collection row is badged by its
kind ("Album" / "Retro" / "Podcast"), a track/subsong/episode row by its actual file format
(FLAC / SID / MP3). Providers emit this directly.

**Phase 4 DONE** (`0118b1ab`): podcast episodes are in global search. `PodcastGlobalSearchProvider` queries
`IPodcastRepository.SearchLibraryAsync` — subscribed feeds by name/author + **only downloaded** episodes
(LocalPath set) by title, joined to their feed; feed row badged "Podcast", episode row badged by file
format; opens via the existing `PodcastTrackStore`. Repo query + Map tested; Podcast suite 53 green.

**All planned work is complete.** Only remaining action: **push branch + open PR** (all four decisions'
outcomes and the whole 1–4 build are in the git history on `feature/CentraliseSearch`).
Commits: `1fc8ccfb` P1, `189ec12a` P2a, `f16fc585` P2b, `957eb103` P2c, `0a581ede` P3a, `aa6a00be` P3b,
`8b437ec5` P3c-i (global live), `63ba91f1` P3c-ii (podcast in-tab discovery).

### UX decision (2026-08-04, confirmed with Damien): global box + podcast's own tab search
Keep ONE global search box in the header across ALL tabs (searches the existing **library**). The Podcasts
tab additionally has its **own** discovery search — reaching the podcast **directory** to find NEW shows to
subscribe to — clearly labelled ("Discover new podcasts" / "Search the podcast directory to subscribe…") so
its different purpose is obvious. Podcast discovery is NOT folded into global search.

## Goal

Replace the current per-tab search with a single **global** search over the user's **local library**
(albums, tracks, retro, and — later — subscribed podcast episodes), presented as **one relevance-ranked
list** with a **format badge** on each row, living in its **own view above the tabs**. Search must stay as
fast as the current per-tab search.

Podcast *network discovery* (finding new shows to subscribe to) is **out of scope** for global search and
stays where it is — a separate concern. Global search only ever searches what the user already has.

## Decisions taken (2026-08-04)

- **Scope:** library only. No network calls on the search path → everything is a fast in-memory/index
  lookup, so "fast as now" is preserved for free.
- **Layout:** single ranked list, not sectioned. Ranking is by a **shared tiered-match convention** (see
  below) so results from different plugins are comparable.
- **UX model:** global search is a new top-level mode with its own box above the tabs; the query persists
  regardless of which tab is (notionally) selected.
- **Ranking home:** the ranker is *behaviour*, so it does **not** go in `Aurena.Extensibility` (contracts
  only). It lives in `Aurena.Core/Search/` (a pure relevance primitive next to `StringExtensions`,
  referenced by every plugin and the host — mechanism, not policy).
- **Who ranks:** the **host** ranks, uniformly, from the visible text on each result. Providers do the
  matching (via their fast index) and hand back candidates; the host classifies each candidate's title
  against the query with the shared ranker and sorts. One ranking implementation → results are comparable
  by construction, and no per-plugin index score leaks into the merge.

## Tiered-match convention

`SearchMatchRanker.Classify(query, candidate)` returns a `MatchTier`, best-first:

| Tier          | Meaning                                                        |
|---------------|---------------------------------------------------------------|
| `ExactTitle`  | candidate equals the query (case-insensitive)                 |
| `TitlePrefix` | candidate starts with the query                               |
| `WordPrefix`  | a word within the candidate starts with the query             |
| `Substring`   | the query appears somewhere in the candidate                  |
| `None`        | no match (filtered out of results)                            |

The enum is ordered strongest→weakest so a lower ordinal is a better match and it sorts directly.
`SearchMatchRanker.Order(items, query, textSelector)` classifies each item, drops `None`, and orders by
`(tier, then candidate text ordinal-ignore-case)` for a stable, deterministic tie-break.

Matching is `OrdinalIgnoreCase`; the query is trimmed; empty/whitespace query matches nothing.

## Phases

Each phase is independently committable with **no behaviour change until Phase 3 wires it in**.

### Phase 1 — tiered ranker (this session) — pure logic, test-first — ✅ DONE
- `Aurena.Core/Search/MatchTier.cs` — the enum.
- `Aurena.Core/Search/SearchMatchRanker.cs` — `Classify` + generic `Order<T>`.
- `Aurena.Tests/Search/SearchMatchRankerTests.cs` — the ranking/merge table, written red-first
  (confirmed 13 red on a throwing skeleton, then 13 green).
- No contract, no provider, no host change, no UI. Nothing consumes it yet except the tests — the ranker
  is developed in isolation precisely because it is the one genuinely tricky bit.
- Uncommitted on `main`. Word-splitting uses whitespace only; fuzzy/subsequence matching deliberately
  omitted (YAGNI — add later with a red test if short queries ever mis-rank).

### Phase 2 — providers

#### 2a — contract — ✅ DONE (commit `189ec12a`)
- `Aurena.Extensibility/IGlobalSearchProvider.cs`: `SearchAsync(query, ct) → IReadOnlyList<GlobalSearchResult>`.
- `Aurena.Extensibility/GlobalSearchResult.cs`: immutable record — `Title`, `Subtitle?`, `Format`,
  `CollectionId` (Guid), `FocusTrackId` (TrackId?).
- **No activation callback** (design changed from the original sketch): opening is **by identity**. The
  host already opens any collection from just its `Guid` id + focus `TrackId` via
  `ITrackStore.GetHydratedItemAsync(Guid)` → `OpenCollectionInDetail` (see
  `MediaPluginsHostViewModel.ResolveNativeCollectionAsync`). So the result stays a pure immutable value —
  no delegate, no domain type crosses the boundary. `GlobalSearchSourceKind` was **dropped** (not needed:
  `FocusTrackId == null` distinguishes a collection hit from a track hit; `Format` gives the badge). Add it
  in Phase 3 only if the UI needs a per-source icon.

#### 2b — Album provider — ✅ DONE
- `AlbumLibraryQueryService.SearchAsync` refactored to build results once via the new public
  `SearchForResultsAsync(query) → AlbumSearchResults` (album snapshots + (track, album) pairs); the
  event-publishing path and the provider both call it — no duplicated search+hydrate body. Existing search
  tests stay green (372 total in Album.Plugin.Tests).
- `Search/AlbumGlobalSearchProvider.cs` (`internal`, registered `AddSingleton<IGlobalSearchProvider, …>`
  in `Search/ServiceCollectionExtensions.cs`). Pure `internal static Map(AlbumSearchResults)` does the
  mapping; album → `Format = "Album"`, `FocusTrackId = null`; track → `Format` = upper-cased file
  extension, `FocusTrackId = track.Id`. 5 mapping tests, red-first.
- Note: the `"Album"` badge for album rows is a placeholder — Phase 3 UI may prefer the album's dominant
  track format or no badge on album rows.

#### 2b (original spec, retained for reference)
- New `internal` `AlbumGlobalSearchProvider : IGlobalSearchProvider` in `Album.Plugin`, registered in the
  plugin's DI wiring (find where `ISearchService`/`AlbumLibraryQueryService` are registered).
- It must produce the **same** album + track hits as `AlbumLibraryQueryService.SearchAsync`
  (`ISearchService.SearchAlbums` → `AlbumCache.TryGet` for album rows; `ISearchService.SearchTracks` →
  `IAlbumRepository.GetTracksByIdsAsync` for track rows, paired with their cached album), but **return**
  them as `GlobalSearchResult`s instead of publishing `AlbumSearchResultsEvent`/`TrackSearchResultsEvent`.
- **Do not duplicate** that search+hydrate body. Refactor `AlbumLibraryQueryService` to expose the raw
  results once (e.g. `Task<AlbumSearchResults> SearchForResultsAsync(query)` returning the album snapshots
  + (track, albumSnapshot) pairs); have both the existing event-publishing `SearchAsync` and the new
  provider call it. Keep the existing tests green.
- Mapping: album row → `Title = snapshot.Name`, `Subtitle = snapshot.Artist`, `Format = "Album"` (or the
  album's dominant format), `CollectionId = snapshot.CollectionId`, `FocusTrackId = null`. Track row →
  `Title = track.Name`, `Subtitle = album.Name`, `Format = Path.GetExtension(track.FilePath).TrimStart('.')
  .ToUpperInvariant()`, `CollectionId = album.CollectionId`, `FocusTrackId = track.Id`.
- Unit-test the provider (matches map correctly, format derived, blank query → empty). Red-first on any
  behaviour that must hold.

#### 2c — Retro provider — ✅ DONE
- `RetroMediaLibrary.SearchItemsAsync` refactored to build results once via the new public
  `SearchForResultsAsync(query) → RetroSearchResults` (collection summaries + (snapshot, collection) pairs);
  the event handler and the provider both call it — no duplicated search/hydrate/filter/sort body.
- `RetroTrackSnapshot` gained a `Format` field (upper-cased file extension, e.g. "SID"/"AY") computed in
  `From` — `DisplayFileName` strips the extension and the snapshot has no `FilePath`, so the badge source
  had to be added there. Only `From` constructs the snapshot, so the extra positional field was safe.
- `Search/RetroGlobalSearchProvider.cs` (`internal`, registered `AddSingleton<IGlobalSearchProvider, …>`).
  Pure `internal static Map`: collection → `Format = "Retro"` (placeholder, same caveat as album's
  "Album"), title via `RetroCollectionNaming.DisplayName`, `FocusTrackId = null`; subsong → `Format =
  snapshot.Format`, title `"{name} ({subsong+1})"` (mirrors in-app retro search), `FocusTrackId = track.Id`.
  Opens via `(Guid)collection.Id`. 5 mapping tests, red-first. Retro suite 110 green.
- **Phase 2 complete.** Both local providers (Album, Retro) contribute `IGlobalSearchProvider`s; still no
  host UI — that is Phase 3.

### Phase 3 — host global-search mode + merged results view (biggest)

#### 3a — ranker best-of-fields — ✅ DONE (commit `0a581ede`)
- `SearchMatchRanker.ClassifyBest(query, params string?[])` — strongest tier across fields (nulls skipped),
  so a result matching only on its subtitle isn't dropped. `Order<T>` reworked to rank by best-of-fields
  with a single tie-break key (the title). Red-first.

#### 3b — GlobalSearchViewModel (merge/rank engine) — ✅ DONE (commit `aa6a00be`)
- `Aurena.App/Hosts/GlobalSearchViewModel.cs` (`internal`). Injects `IEnumerable<IGlobalSearchProvider>` +
  `IEnumerable<ITrackStore>` + bus + dispatcher + logger. `Query` (reactive, self-throttled 300 ms/Skip(1)/
  DistinctUntilChanged) → `RunSearchAsync`: fans out in parallel, merges, ranks via
  `SearchMatchRanker.Order(hits, query, r => [r.Title, r.Subtitle], r => r.Title)`, `Results.ReplaceWith`.
  Latest query wins (CTS Interlocked.Exchange + CancelAsync); a throwing provider logs + contributes nothing
  (`SafeSearchAsync`). `OpenAsync(result)` re-hydrates the native collection via `ITrackStore
  .GetHydratedItemAsync(result.CollectionId)` then `PublishOpenCollection(collection, result.FocusTrackId)`
  — reuses the existing host open path. 5 tests (merge+rank, subtitle-only, blank-clear, provider-throws,
  open). **Not yet registered in DI or shown by any view.**

#### 3c — host wiring + Avalonia UI — NEXT (goes live; do with the app running to verify visually)
1. **DI:** register `GlobalSearchViewModel` (singleton) in the host composition (where
   `MediaPluginsHostViewModel` / plugin VMs are registered).
2. **View state:** add `MediaBrowserViewType.GlobalSearch`. Decide how it's entered — a search box **above
   the tabs** (own header row) that, on non-blank text, switches `SelectedMediaBrowserView` to `GlobalSearch`
   and binds to `GlobalSearchViewModel.Query`; blank returns to `MediaPanels`.
3. **Host transitions:** audit `MediaPluginsHostViewModel.cs` (~249–321) — today `ChangeSelectedMediaPlugin`/
   `RequestPluginTabChange` clear `SearchText` and force `MediaPanels`. Global search lives *above* tabs, so
   a tab switch must **not** clobber it (or global search is its own mode that suspends tab semantics).
4. **Results UI:** a `GlobalSearchView.axaml` list bound to `Results`, each row showing Title + Subtitle +
   a **format badge** `Border` (reuse the retro/album badge styling — see `RetroTrackItemView.axaml` /
   `SearchTrackResultView.axaml`). Row click/Enter → `OpenAsync(result)` (wire a command or SelectedItem).
5. **Delete the old per-tab search** to keep the change *smaller*, not just additive: `SearchText` +
   throttle in `MediaPluginsHostViewModel`, `MediaPluginViewModel.PerformSearch`/`SupportsSearch`/
   `SearchResultsViewModel`, `ISearchResultsViewModel`, and each plugin's per-tab search results VM + events
   (`AlbumSearchResultsEvent`/`TrackSearchResultsEvent`, retro equivalents, podcast). **Caveat:** the
   providers reuse `AlbumLibraryQueryService.SearchForResultsAsync` / `RetroMediaLibrary
   .SearchForResultsAsync`, which the *old* `SearchAsync`/`SearchItemsAsync` event paths also call — keep the
   `SearchForResultsAsync` cores, delete only the event-publishing wrappers + their consumers. Podcast search
   is remote *discovery* (not library) and stays as its own thing — don't fold it in.
6. **Collection badge:** decide album/retro collection-row badge (currently placeholders `"Album"`/`"Retro"`)
   — dominant track format, a kind label, or no badge on collection rows.
- **This is where global search goes live** — verify in the running app (type a query, see albums + retro
  interleaved by relevance with format badges, click through to the collection).

### Phase 4 — subscribed-podcast-episode provider (deferrable)
- Net-new: index subscribed episodes locally and expose an `IGlobalSearchProvider`. Global search ships on
  albums+retro and *gains* podcasts when this provider appears — a clean instance of the house rule "a
  plugin's absence removes functionality, never correctness."

## Key files (as-built references)
- Current per-tab search router: `Aurena.App/Hosts/MediaPluginsHostViewModel.cs`
- Per-plugin search contract today: `Aurena.UI/MediaPluginViewModel.cs`, `Aurena.UI/ISearchResultsViewModel.cs`
- Album index (the "fast" path to wrap): `Plugins/Feature/Album.Plugin/Search/ISearchService.cs`
- Existing album track result row (no format badge yet): `Plugins/Feature/Album.Plugin/Search/SearchTrackResultView.axaml`
