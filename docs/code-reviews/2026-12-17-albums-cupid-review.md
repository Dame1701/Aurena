# Albums.Plugin — CUPID review (2026-12-17)

Read-only review of `Plugins/Feature/Albums.Plugin` (196 .cs / 18 .axaml, ~18.6k lines, migrations and compiled model excluded) against CUPID and `CLAUDE.md`. Six slices were reviewed in parallel; their full findings follow the summary. BUG items marked ✔ were confirmed against the source by the integrator; the rest are from a reading of the code and are not reproduced.

## Status (2026-12-17): worked through on `feature/albums-cupid-fixes`

Every bug in the table below and every theme has been addressed on this branch in three waves (bugs and dead
code; structural splits; repository and track rows). Each bug fix has a test written red first. Full suite
green; Albums.Plugin.Tests 759.

**Deliberately left:**
- `IAlbumWriter.Release` still wraps an EF detach; removing it needs a scope per scanned album.
- `RetroLibrarySource.NormaliseQuery` still carries the Subsonic quirks (now redundant; its tests rely on it).
- Six owner-window dialog blocks outside Albums (two in `Aurena.UI`, four in other plugins) could adopt
  `WindowDialog.ShowModalAsync`.
- Host contracts named after Albums in `Aurena.UI` (`IAlbumArtworkCacheService`, `AlbumIdAndService`,
  `TryGetCachedImage`).

**Check by hand in the app before merging** (none of this has been run outside the tests):
1. Albums tab: grid loads; sort menu (all four options, direction, survives a restart); context menu order and
   separators; artwork sweep progress, message and cancel in the footer.
2. Artwork: a sweep and a manual "get artwork" still find online art and fall back to `folder.jpg`.
3. Search and first-letter browse with an accented capital ("Édith", "Ørjan").
4. Edit mode: change a title and save (Save turns off, rows update, no prompt on exit); folder-sync prompt;
   a rename that moves the folder (Workflows tab, playback stops only after the save); drag-reorder then
   exit without saving reverts; switching album while editing leaves edit mode.
5. Track rows: edit boxes bind and clamp (`Edit.*`); fingerprint spinner and icons during a scan
   (`Fingerprint.*`); the sidecar button is disabled mid-scan; multi-disc selection and scroll-to-playing.
6. Fingerprint scan with `fpcalc` present and absent.
7. Sidecar editors (album and track): edit, save, leave prompt; name and index update after save.
8. Dialogs: track info, merge (including closing mid-merge), fix durations; each over the main window.
9. Rescan of a multi-disc album; scan of a fresh folder with no `album.json`.
10. Play a local file and a podcast URL; the source-format readout appears.
11. AcoustID confidence slider saves once after you stop dragging.

## Bugs first (fix red-first)

| # | Where | Bug |
|---|---|---|
| 1 | `Albums/AlbumRelocateDescriptorProvider.cs`, `PendingDeletesService.cs` | **FIXED on `fix/album-relocation-nested-folders`.** Relocation copied every sub-folder and clean-up deleted the old folder recursively, so a sub-folder scanned as its own album (or the album's own new folder, when the move landed inside the old one, e.g. `Queen/` → `Queen/Greatest Hits/`) was destroyed. Now both use `AlbumFolder`: an album owns its own files plus sub-folders holding no audio; the folder is removed once nothing else is left |
| 2 ✔ | `MediaScan/TrackIdentificationService.cs:208` + `Tracks/AlbumSaveCoordinator.cs:121` | Any save exception returns `NotFound`; coordinator only checks `Conflict` → failed save reported as saved, search re-indexed, relocation submitted |
| 3 | `Tracks/AlbumSaveWorkflow.cs:64-76` | Model mutated, `AlbumUpdatedEvent` published and session rebaselined *before* persisting |
| 4 ✔ | `Albums/AlbumLibraryQueryService.cs:107` | Load exception skips the first-batch flush → grid spinner sticks |
| 5 ✔ | `Tracks/TrackListViewModel.cs:581` | Reload swaps in hydrated album after an `await` without checking the album is still open |
| 6 ✔ | `Tools/MergeAlbum/MergeAlbumAction.cs:109` | Merge forces every source track to disc 1 |
| 7 | `Albums/AlbumDbStoreNode.cs:147` | Rip rollback never clears AlbumCache/search index → ghost album |
| 8 | `Metadata/SidecarService` | Sidecar written in place (`File.Create`) → crash mid-write loses user edits on next scan; write temp + move |
| 9 | `MediaScan/TrackScanService.cs:585-599` | 10 s TagLib timeout can't stop a started read; early user cancel reported as "timed out" |
| 10 | `Albums/AlbumMediaLibrary.cs:204-212` | Unlocked single `State` slot shared by scan/rebuild/rip |
| 11 | `Albums/AlbumFolderSyncService.cs:52-69` | Locked-file check by bare filename; ReadWrite/FileShare.None open flags read-only files as locked |
| 12 | `Artwork/AlbumArtworkCacheService.cs:154-200` | Preload entries hold an unowned ref → never evicted; replace disposes bitmaps views may hold |
| 13 | `Tools/DurationFix/FixDurationsDialog.axaml.cs:32-44` | Unguarded background task → dialog stuck open on throw; cancel counted as failure |
| 14 | `Tracks/TrackFingerprintViewModel.cs:96-139` | Only OCE caught; network failure goes to the default ReactiveUI handler |
| 15 ✔ | `Tracks/AudioFileProbe.cs:93` | Bitrate fallback `new FileInfo(url)` throws for http(s) sources |
| 16 | `Tracks/TrackEditSession.cs:216` | Baseline stores raw index, edit field clamps 1..99 → index-0 track opens dirty |
| 17 | `Integrations/Library/AlbumLibrarySource.cs:63,128,151,174` | SQLite `lower()` (ASCII) vs `ToLowerInvariant()` → non-ASCII initials never match |
| 18 ✔ | `Shared/AlbumPickerItemViewModel.cs:27` | Tooltip says 6, caller limit is 5 |
| 19 | `Albums/PendingDeletesService` | Deletes a queued path at launch even if it is a live album folder again |

## Delete first (makes the codebase smaller before refactoring)

- `SaveTrackTagsRequestedEvent` + its subscription + `AlbumTagWriter` handler path ✔ — no production publisher (tests only); it also carries a broken filename match and a mutable payload.
- `FingerprintMatchDialog*`, `TrackReleaseChoiceViewModel`, `TrackFileInfo.Duration`.
- `AlbumSortKey.Order`, `FindByReleaseGroupIdAsync`, picker single-select + `SetResults/UpdateResult/RemoveResult/ClearResults`, `AlbumCache.Values`.
- `WriteBaselineAsync`, `WriteAlbumBaselineAsync`, `IsFpcalcAvailable` (check tests).

## CUPID themes (by how much they hurt the next reader)

1. **U — god types around the edit/save flow.** `TrackEditSession` exposes a reset sequence that four owners hand-run instead of owning `Begin/Rebaseline/End`; `AlbumSaveWorkflow` (10 deps, 7 jobs) and `AlbumSaveCoordinator` overlap. `TrackListViewModel` (681), `AlbumGridItemViewModel` (9 deps, DB+IO+dialogs), `AlbumsPluginViewModel` (artwork-workflow projection), `ArtworkService` (subscriber+sweep+4 vendors+IO), `TrackScanService` (611), `TrackIdentificationService` (identify + persist + pass-through), `AlbumLibrarySource` (498).
2. **C/D — no anti-corruption at vendor seams.** TagLib read in three places with raw `TagLib.File` handed to callbacks → one `ITagReader` returning an immutable `EmbeddedTags`. Cover-art providers → `ICoverArtSource` per vendor. GStreamer probes (`AudioFileProbe`, `DurationFixService`, `AlbumPcmProvider` format probe) are statics with no seam; `GstState` leaks into the engine. Subsonic client quirks live in `AlbumLibrarySource`.
3. **P — failures disguised as answers.** `NotFound` for exceptions, MusicBrainz errors cached as "no match" for the session, tag search reported as confidence 1.0 Matched, `ResolveAlbumAsync` reads as a query but mutates. Three different parse-or-fallback rules for the same edit fields.
4. **C — dialog port bypassed.** `IEditorDialogs` exists but `AlbumPickerDialog`, `TrackInfoDialog`, `UnsavedChangesDialog`, `ConfirmDialog` are called as statics from VMs; the owner-window/TCS block is copy-pasted (~25× repo-wide) → one shared `ShowModalAsync` plus route through the port.
5. **P/RULE — "album removed" fan-out written 5 times** with diverging steps; `AlbumScanSession` writes cache/index off the album lane.
6. **D — names.** `…Workflow` classes in Tracks/ are editor command handlers, not engine workflows; `Shared/` has one consumer; `IAlbumContextAction` lives in Tracks/; `AlbumsAddedEvent` means "grid batch"; sort mode stringly typed despite `AlbumSortMode`; relocation graph built in Tracks/ though its nodes live in Albums/.
7. **Events.** `AlbumRipCompletedEvent` is integration but single-assembly → domain; two `MediaScanSettingsChangedEvent` types; `AlbumIndexBackfillRequestedEvent` missing `IAppCommand`; `AlbumMergeCompletedEvent` outside `Events/`.
8. **Repository.** 22-member `IAlbumRepository`; tracked vs read-only only half-named; `ExpectVersion`/`Detach` leak the EF change tracker; `AddOrUpdateAsync` version bump scans the whole ChangeTracker; entities flow out as the working type (`ArtworkPath` null unless `MediaPool` hydrated). Stage-only rule holds; no stray `public` found in Data/Tools/Shared.

What holds up: workflow-node parameters respect the "params live with their node, internal" rule; Views are gesture glue only; bus handlers in VMs use `OnUi`; `MusicBrainzClient` DTOs are nested/internal with translation beside the client.

---

# Slice: albums-core

# Albums.Plugin CUPID review — slice `albums-core`
Scope: `Albums/` (.cs + .axaml), `Events/`, `Badges/`, `RegisterPlugin.cs`. Root: `Plugins/Feature/Albums.Plugin/` (paths below relative to it).
Ranked by how much each hurts the next reader. BUG = real defect; confidence stated. Size S/M/L.

## 1. BUG — relocation flattens multi-disc albums, then deletes the old folder (data-loss path). Confidence: medium (hinges on disc sub-folders being one album, which this slice's own comments say they are)
- `Albums/AlbumPointerFlipNode.cs:41-51` builds each track's new path as `targetDir + Path.GetFileName(track.FilePath)` ("tracks live directly in the album folder"). `Albums/AlbumRelocateDescriptorProvider.cs:63-66` copies with `AllDirectories` and preserves sub-structure (`CD1/01.flac` -> `target/CD1/01.flac`). `RescanAlbumAsync` (`AlbumCommandHandler.cs:123-124`) and `AlbumFileInventory.cs:8` both say multi-disc albums span sub-folders. Result: pointer flip points at `target/01.flac` (does not exist), then `AlbumCleanupNode` queues the old folder for deletion.
- Fix: derive the new relative path from the track's path relative to the old album dir (same `GetRelativePath(oldDir, source)` the copy uses); share that mapping between the two classes. Size: S. (Also add a multi-disc relocation test, red first.)

## 2. P/U/RULE — "album removed" fan-out written five times with diverging steps; one path forgets the cache + index; two run off the lane
Same job (DB delete -> `AlbumCache.Remove` -> search-index removal -> `AlbumRemovedEvent` -> `TracksRemovedEvent`) at:
`AlbumCommandHandler.cs:221-234` (Delete), `:278-305` (RemovePool), `AlbumScanSession.cs:219-246` (Prune), `AlbumDbStoreNode.cs:147-155` (Rollback) and the stale-track half in `AlbumCommandHandler.cs:173-191` / `AlbumScanSession.cs:251-260` (re-publish `AlbumUpdatedEvent` after prune — the comment at `AlbumScanSession.cs:250` literally says "same fix as the single-album rescan").
- Order differs per copy (cache vs index vs event). **BUG**: `AlbumDbStoreNode.RollbackAsync` publishes `AlbumRemovedEvent` but nothing removes the placeholder from `AlbumCache` (only `AlbumTrackStore` and the VM subscribe to it) or from the search index (a mid-rip scan may have indexed it) -> ghost album in search results after a faulted rip.
- `AlbumScanSession` (runs on the scanner thread, not the album lane) mutates `AlbumCache` and the Lucene index directly (`:234-244`); `AlbumCache` is a ConcurrentDictionary so it does not tear, but this is the "off-lane write" the house rule forbids, and `CLAUDE.md`'s lane rationale is the reason `AlbumCommandHandler` exists.
- Fix: one `AlbumRemovalEffects` (or a lane handler on `AlbumRemovedEvent` that drops cache + index entries) that every site calls/publishes to; same for "album lost tracks". Callers do DB work and publish only. Also removes ~60 lines. Size: M.
- Stale comment `AlbumCommandHandler.cs:265-269`: RemovePool says it "reuses DeleteAlbumAsync per album" — it does not (inlines its own delete).

## 3. BUG — scanner-state is a lossy single slot written by three activities with no lock. Confidence: medium
`AlbumMediaLibrary.cs:204-212` (`LoadingAlbumsFromDb` -> `Idle`), `:134`/`:147` (`ScanningMusic` -> `Idle` on session dispose), `:166` (`RebuildAsync` gates on `State != Idle`). A grid load that finishes during a scan sets `Idle` while the scan runs; a scan that finishes during a load does the same. A rebuild started then passes the gate and `ClearIndex()`es under a live scan. `BeginScanAsync` also only checks `_isRebuilding`, not a running load. The `volatile` + `_scanLock` only protect `_isRebuilding`.
- Fix: replace `State` with a counter/flags of in-flight activities taken under `_scanLock` (or a `SemaphoreSlim` busy gate); `State` is also `public get/set` but nothing outside the class reads it (grep) -> make it private. Size: S.

## 4. BUG — a failed grid load leaves the tab on its loading spinner forever. Confidence: high
`AlbumLibraryQueryService.cs:107-110` swallows every exception ("Failed to scan album media library" — wrong verb too). The initial batch (`isInitialBatch`) is only published on success (`:102-105`) and is the only thing that clears `AlbumsPluginViewModel.IsLibraryLoading` (`AlbumsPluginViewModel.cs:274`). A DB error before the first flush = no event = spinner for the session.
- Fix: in the catch, publish an empty initial batch (or a `…LoadFailed` notification the VM turns into the empty/error state); fix log text. Size: S. Red-first test with a throwing repository.

## 5. BUG — filename-sync "locked" matching is by bare file name, so same-named files on other discs are skipped. Confidence: medium
`AlbumFolderSyncService.cs:52-55` records `Path.GetFileName`, `:69` matches on `GetFileName`. Multi-disc albums routinely have `01 Intro.flac` on each disc: one locked file silently suppresses the rename of its namesakes, and the user is shown a single name. Also `IsFileLocked` (`:213-224`) opens ReadWrite/FileShare.None, so a read-only file (NAS pool) is reported "locked".
- Fix: carry `TrackId`/absolute path in `FilenameSyncPlan.Locked…`; probe with read-only share-aware open or `FileAccess.Read`. Size: S.

## 6. BUG — retry queue can delete a folder that is live again. Confidence: medium-low
`PendingDeletesService.cs:51-73` deletes everything left in the queue at next launch. `AddAsync` (`:22-33`) goes to length to avoid a stale "already deleted" entry, but a delete that *failed* (locked) and then the user renames the album back (path occupied by the live album) is deleted wholesale at startup. Same data-loss class its own comment describes.
- Fix: `ProcessAsync` should skip (and drop) a path that is currently some album's `DirectoryPath` (pass a predicate, as the library already holds the cache). Size: S. Also: it queues *folders* only — rename `PendingFolderDeletes`; it reaches into `Albums.Plugin.Artwork` for `AlbumJsonContext` (`:2`, `:122`) — give the queue its own context (C).

## 7. Dead production path + RULE (immutability): `SaveTrackTagsRequestedEvent`
- `Events/SaveTrackTagsRequestedEvent.cs:13-20`: no `new SaveTrackTagsRequestedEvent` outside `Albums.Plugin.Tests/AlbumTagWriterTests.cs` (repo-wide grep). Production reaches the tag writer another way (`WriteTagsNode`), yet the event, `AlbumMediaLibrary.cs:73`, `AlbumCommandHandler.SaveTagsAsync` (`:97-100`) and `IAlbumTagWriter.SaveTagsAsync(event, …)` all exist to serve it. Code nothing runs.
- It is also not deeply immutable: `IReadOnlyList<TrackTagUpdate> TrackUpdates` is a mutable-list-in-disguise; the rule wants `ImmutableArray<TrackTagUpdate>`.
- Fix: delete the event + subscription + handler body, have `IAlbumTagWriter` take plain args (id, name, artist, year, `ImmutableArray<TrackTagUpdate>`); `TrackTagUpdate` moves beside the writer. Size: S (and net-negative).

## 8. RULE — event classification / naming drift in `Events/`
- `AlbumRipCompletedEvent` (`Aurena.Core/Events/Integration/AlbumRipCompletedEvent.cs:9`, `IIntegrationEvent`): sole publisher `AlbumFinaliseNode.cs:51` and sole subscriber `AlbumMediaLibrary.cs:71` are both Albums.Plugin -> by the house rule it is a domain event; it should be an `internal` `Events/` type (and then `AlbumFinaliseNode` + `AlbumMergeCompletedEvent` read as siblings). Size: S.
- `Events/MediaScanSettingsChangedEvent.cs` has the same name as `Aurena.Core.Events.Integration.MediaScanSettingsChangedEvent` (scan concurrency). Two live events, one name, different payloads — one `using` away from publishing the wrong one. Rename to `AcoustIdSettingsChangedEvent` (also matches its persistence key `Album.Plugin:AcoustId`). Size: S.
- `Events/AlbumIndexBackfillRequestedEvent.cs:14` is an imperative "do the backfill" but carries no `IAppCommand` (every other `…Request(ed)Event` here does). It is also AlbumTrackIndexer's private self-signal (`Tracks/AlbumTrackIndexer.cs:40,46`) sitting in the shared `Events/` folder; move it next to its only user. Size: S.
- Suffix drift: `RescanAlbumRequestEvent`, `DeleteAlbumRequestEvent`, `AlbumArtworkRequestEvent` vs `SaveTrackTagsRequestedEvent`, `AlbumIndexBackfillRequestedEvent` (and `Album…Request` vs `…AlbumRequest` word order). Pick one. Size: S via codemod.
- `AlbumSortChangedEvent(string SortMode, …)` (`Events/AlbumSortChangedEvent.cs:8`): stringly typed although `AlbumSortMode` exists (`Data/AlbumSortKey.cs:22`). The VM has its own parallel string switch (`AlbumsPluginViewModel.cs:103-116`) and magic strings `"Artist"/"Album"/"Year"/"DateAdded"` at `:132-135`, while the query service parses with `AlbumSortKey.ParseMode` (`AlbumLibraryQueryService.cs:60,157`). Three parsers of one persisted value; "DateAdded" is the odd one out (label "Date Added"). Fix: event carries `AlbumSortMode`; persistence writes `ToString()`; VM uses `ParseMode` once. Size: S.
- Immutability otherwise OK: `AlbumAdded/Updated/AlbumsAdded` carry the frozen `AlbumSnapshot`/`ImmutableArray`; the rest are ids/primitives/enum. Classification of the other 10 events is right (all consumed within the assembly).

## 9. U/P — `AlbumGridItemViewModel` is a god view-model (324 lines, 9 ctor deps)
`Albums/AlbumGridItemViewModel.cs`: grid tile state *and* DB reads (`IServiceScopeFactory` -> `IAlbumRepository`, `:259-270`, `:308-321` — service location in a VM), *and* artwork file IO (`ApplyImportedArtworkAsync` `:201-216`: `Directory.CreateDirectory` + `File.Copy`), *and* workflow submission (`AnalyseLoudnessAsync` `:236-245`), *and* delete-scope policy (`:283-304`), *and* three different dialog mechanisms (`Interaction` `:147`, `Func<Task<bool>>` `:149`, `Func<…>` `:156`). One of these exists *per realised tile*.
- Also: `ContextActions` (`:91-99`) is a property that re-queries every contributor and builds `ToContextInfo()` twice per action on each read.
- `ApplyImportedArtworkAsync` has no failure handling; an IO error propagates out of a `ReactiveCommand` with no `ThrownExceptions` subscriber (ReactiveUI default handler throws) — likely app-crashing on a deleted source file or read-only pool. Unverified at runtime.
- Fix: move artwork-import file work to `IAlbumArtworkService`/`ArtworkService` (it already owns the store path), put hydration + `FolderContentReport` in a small `AlbumHydrator`/`AlbumDeletionPlanner` injected as one dep, build the menu list once; use one dialog mechanism (Interactions). Size: M.
- Scope-key coupling: the VM writes `Album.Id.ToString()` into the loudness node (`:243`) and `AlbumsPluginViewModel.cs:339` parses it back with `AlbumId.TryParse`. Put `ScopeKeyFor(albumId)`/`TryAlbumIdFrom(key)` on `AlbumFacetMapper`. Size: S.

## 10. P — `AlbumGridItemViewModel.HasArtwork` lies
`:103-107`: `HasArtwork => ArtworkPath is not null`, and `ArtworkPath` is non-null whenever the *pool resolves* (`:103-105`), not when a cover file exists. `AlbumsPluginViewModel.AlbumUpdated` (`:313`) uses the same test to decide whether to refresh artwork. The XAML binds `CollectionTile.HasArtwork` to it (`AlbumsPluginView.axaml:29`). `GetArtwork` (`:186`) does the real `File.Exists` check separately. Fix: rename to `ArtworkPath`-only usage, or make `HasArtwork` mean the file exists (cached, refreshed in `ArtworkUpdated`). Size: S. (Check what `CollectionTile` does with it before changing.)

## 11. U — `AlbumsPluginViewModel` has three jobs; ctor is 120 lines
`Albums/AlbumsPluginViewModel.cs`: (a) grid collection + bus handlers `:262-345`; (b) sort options/mode/persistence `:69-135,352-391`; (c) the artwork-sweep workflow projection (`:172-222`, `:405-510`, ~130 lines, 5 properties, 2 commands, `_artworkWorkflowId`) which reads `WorkflowStatusSnapshot` shapes (`NodeNames.Length == 1`, `CurrentNodeOf`) — workflow knowledge in a grid VM.
- Fix: extract `ArtworkSweepViewModel` (owns status projection, adopt-in-flight, submit/cancel; XAML binds `ArtworkSweep.…`) and a `SortOptionsViewModel` built from `AlbumSortMode` (drops the four copy-pasted `SortOption` literals + `SelectCommand = null!` two-step). VM falls to ~200 lines. Size: M.
- `AlbumsPluginViewModel.cs:99-100` and `AlbumLibraryQueryService.cs:59-61` both read `"Album.Plugin:SortMode"/"SortDescending"`; `RegisterPlugin.cs:37,43` and `AcoustIdSettings.SectionName` own the same prefix as literals. Introduce `AlbumSettingsKeys` consts (and use `AcoustIdSettings.SectionName` in `RegisterPlugin.cs:43`). Size: S.
- Both `AlbumsPluginViewModel.InitialiseOnceAsync` (`:258`) and `AlbumMediaLibrary.StartAsync` (`:103`) `PublishLatest` the same `MediaLibraryRequestItemsEvent` — two triggers for one load (the second resets the grid via `ResetTo`). Decide one owner. Size: S.
- Tab name `"Albums"` is a literal at `AlbumsPluginViewModel.cs:227,229`, `AlbumMediaLibrary.cs:119,192`, `AlbumsOnboardingStep.cs:13`; the comment at `:118` ("Matches AlbumsPluginViewModel.PluginName") is the sign. One const. Size: S.

## 12. U/I — `AlbumCommandHandler.RescanAlbumAsync` (`:105-197`, 90 lines) does five jobs
Cache lookup, DI-scope + repo wiring (it hand-rolls what `WithRepositoryAsync` exists for, `:113-115`), folder enumeration (`:131-159`), scan, stale-prune + index + 3 publishes. Fix: extract `AlbumFolderInventory.CurrentFilesFor(album, pool)` (pure-ish, testable) and use `WithRepositoryAsync`; with finding 2 the tail collapses. `DeleteAlbumAsync` (`:201-263`) similarly splits into "remove from library" and "remove files". Size: M.
- `OnAlbumMergeCompletedAsync` (`:81-95`) picks `newAlbums[0]` as "the" final album — order of the scan's discovery list is the contract; carry the album id/location in `AlbumMergeCompletedEvent` instead. Size: S.
- The class's header comment (`:24-29`) is the explanation for a lane convention the code does not enforce (see 2). Name is `…CommandHandler` but it handles notifications too (`OnAlbumAdded`, `OnAlbumUpdated` are cache projections). Size: S.

## 13. D/P — event names that lie
- `AlbumsAddedEvent` (`Events/AlbumsAddedEvent.cs`) is "a batch of the grid load stream" (`IsInitialBatch`, `PreSorted`) — not albums being added to the library (that is `AlbumAddedEvent`, singular). Two near-identical names, opposite semantics; subscribers (`AlbumTrackStore.cs:42`, VM `:136`) must read flags to know. Rename `AlbumGridBatchLoadedEvent` (or `AlbumLibraryPageLoadedEvent`); `new AlbumsAddedEvent(snapshots, true, isInitialBatch)` (`AlbumLibraryQueryService.cs:168`) uses a bare `true` — name the args. Size: S.
- `QueueFolderDeletionAsync` (`AlbumFolderSyncService.cs:92-96`) tries to delete now, queues only on failure, *and* then prunes empty ancestors — the name says only "queue". Fix: `DeleteFolderAsync` or split the ancestor pruning out. Size: S.

## 14. U/C — `AlbumFolderSyncService` mixes four jobs; `AlbumMediaLibrary` mixes five
- `AlbumFolderSyncService.cs`: pure path layout (`ComputeNewAlbumDirectory`, `ResolveArtistParentDirectory`, static, `:102-143`), filename-sync plan/execute (`:48-90`), folder deletion + empty-ancestor pruning (`:92-184`). The interface exposes only 3 members; consumers of the statics bind to the concrete class. Fix: `AlbumFolderLayout` (static, pure) + keep sync service for rename + move pruning next to `PendingDeletes`. `AlbumCleanupNode.cs:29-30` then names what it uses. Size: M.
- `AlbumMediaLibrary` (219 lines): hosted-service startup, `ISearchIndexRebuilder`, `IMediaScanConsumer`, scan-gate state machine, 9 bus subscriptions in the ctor (DI constructor with side effects — nothing is subscribed until something resolves it, and `AddHostedService` happens to do that). `BeginScanAsync` passes **nine** collaborators into the static `AlbumScanSession.BeginAsync` (`:145-147`), which then forwards them again to a nine-arg private ctor (`AlbumScanSession.cs:50-70`). Fix: `AlbumScanSessionFactory` registered in DI holding those deps; library keeps the gate and subscriptions. Size: M.
- `AlbumScanSession.PruneOrphansAsync` (`:161-265`, 105 lines) = decide + delete + cache + index + publish + log; it collapses to ~40 once finding 2 lands. Also `Directory.Exists(p.RootPath)` (`:144`) re-derives pool reachability the scan coordinator already partitioned (`scannedPoolIds`): redundant, and it would be wrong for a mounted-but-empty NAS mount point (unverified). Size: S.

## 15. I/C — own menu items in code-behind with magic order numbers
`AlbumContextMenuButton.axaml.cs:102-109` hard-codes the album's five entries `(20,30,50,60,100)` in a view, in the same number space as contributed `Order`s (`AlbumGridItemViewModel.CollectionActionOrder = 10`, `:29`); group separators come from `Order/100`. The VM already owns those commands; the view should render `vm.MenuEntries` (own + contributed, sorted). Size: S-M.

## 16. Smaller items
- `AlbumCache.cs:19` `Values` has no callers (grep); `Cache(...)` (`:23`) reads `_cache.Cache(x)` — rename `Upsert`. `Tracks/AlbumTrackStore.cs:23,42-53` keeps a second resident `Dictionary<Guid, AlbumSnapshot>` fed by the same three events: two caches of the same snapshots, in two slices. Size: S (S+ if unified).
- `AlbumSearchIndexing.Index(ISearchService, …)` (`Albums/AlbumSearchIndexing.cs`) is an adapter over `ISearchService` hiding in the Albums folder; make it `searchService.IndexAlbums(...)` beside the service so Search/other callers compose it. Size: S.
- `AlbumRelocatePayload(AlbumId, TargetDirRelative)` (`AlbumRelocateDescriptorProvider.cs:12`) and `AlbumPointerFlipNodeParameters` (`AlbumPointerFlipNodeParameters.cs:7`) are the same shape; serialising the payload with reflection (`:30`) while the plugin otherwise uses source-gen contexts. Size: S.
- `AlbumDbStoreNode.StartAsync` (`:43-125`): folder + sidecars + DB claim + bus publish; re-running a resumed workflow rewrites sidecars (`:59-79`) that a scan/write-tags may have since updated. Order is intentional (documented) but consider "write sidecars only when the row is newly claimed". Size: S.
- `AlbumFinaliseNode` fire-and-forget by design (documented) — fine, but `Succeeded` is returned before the album is reconciled/indexed, so a later node that depends on it (none today) would race. Note for the next producer.
- `DeleteAlbumRequestEvent.cs:12-13` claims AlbumMediaLibrary is "the single album bus subscriber"; it is not (ArtworkService, AlbumTrackStore, TrackListViewModel subscribe too). Update or drop the claim.
- `AlbumsPluginViewModel.OnAlbumDeleteFailed` is the only error surface and only handles delete failure; rescan/artwork errors only log. (observation, no fix proposed)
- `Badges/` and `AlbumsOnboardingStep`, `AlbumPoolContentContributor`, `AlbumIngestionContributor` (plugin-boundary contributors): no CUPID issues; boundaries respected (nodes' parameters stay internal, producers go through `IAlbumIngestionContributor`).

## Themes
1. The album lifecycle has no single owner: "removed", "lost tracks", "added" are re-implemented at each call site, so cache/index/event steps drift and the lane rule is enforced by comment.
2. Big objects with two or three jobs (`AlbumsPluginViewModel`, `AlbumGridItemViewModel`, `AlbumMediaLibrary`, `AlbumFolderSyncService`, `RescanAlbumAsync`) hide the real seams; the worst defects (1, 3, 4, 5) live where jobs meet.
3. Stringly/literal glue (sort mode, `"Album.Plugin"` keys, `"Albums"` tab name, scope keys) and a few misleading names (`AlbumsAddedEvent`, `HasArtwork`, `QueueFolderDeletionAsync`, duplicate `MediaScanSettingsChangedEvent`) cost more reading time than any structural issue; event classification is mostly right (exceptions: `AlbumRipCompletedEvent`, `SaveTrackTagsRequestedEvent`).

# Slice: tracks-edit-save

# Albums.Plugin CUPID review: slice `tracks-edit-save`
Root: /Users/damien/AzureProjects/aurena/Plugins/Feature/Albums.Plugin/Tracks (read in full; 19 files)
Line refs are into the file named. Ranked by how much each hurts the next reader. Nothing here was run.

## Answer to the two focus questions
1. Edit->save flow: NOT cleanly split. There are four overlapping owners of "the session's state transitions": `AlbumMetadataEditorViewModel` (enter/exit), `AlbumSaveWorkflow` (post-save rebaseline), `AlbumEditOperations` (relocation adoption, fingerprint apply) and `TrackEditSession` (the state). Each hand-runs the same 4-step choreography on the session. Coordinator vs workflow is a sound split in intent (coordinator = persist, workflow = UI orchestration), but the coordinator does four jobs and the workflow does seven.
2. Node params rule: respected. `WriteTagsNodeParameters` is `internal`, sits beside `WriteTagsNode`, holds only `AlbumId`, and other plugins get the node via `IAlbumIngestionContributor` (exists in Aurena.Extensibility). The save workflow builds only its own plugin's nodes plus the engine-owned `FileCopyNodeParameters`. Nothing to change for the rule itself; see finding 9 for a small duplication around it.

## Findings (ranked)

1. BUG/P - A failed DB write is reported as a successful save. `AlbumSaveCoordinator.cs:121`
   `TrackIdentificationService.SaveAlbumEditAsync` returns `NotFound` for any swallowed exception (MediaScan/TrackIdentificationService.cs ~L200), but the coordinator only tests `== Conflict`. `NotFound`/failure falls through to search re-index and `Saved`, so the session is declared clean and a relocation is submitted against metadata that never landed.
   Fix: switch on the outcome; treat anything but `Updated` as failure (or `Conflict`) and return it in `AlbumSaveResult`. Size S.

2. BUG/P - Session is rebaselined and an `AlbumUpdatedEvent` is published BEFORE anything is persisted. `AlbumSaveWorkflow.cs:64-76`
   Order is: mutate live model -> publish `AlbumUpdatedEvent` (unsaved values; smart-playlist indexer `AlbumTrackIndexer:37` and `AlbumTrackStore.Cache` ingest them) -> `RecaptureEditBaseline` -> save. On exception/conflict the DB, the facet index and the store cache hold different truths, and the baseline says "clean". The Conflict comment (`:249-251`) says "leave the edit session dirty ... instead of recapturing", which is false: it was recaptured at :76. It stays dirty today only by accident (see finding 5: the resubscribe's initial emit fills `ProposedSidecar`); an album with no sidecars loses dirtiness. On success the event is also published twice (`:70` and inside `SaveAlbumEditAsync`).
   Fix: snapshot -> save -> only on `Updated` mirror to the model and rebaseline; drop the line-70 publish (the service already publishes). Size M.

3. U/P - `AlbumSaveWorkflow` is a 10-dependency god orchestrator. `AlbumSaveWorkflow.cs:34-44`
   Jobs: confirm dialogs, conflict gate, in-memory mirroring, event publish, session rebaseline, relocation planning (disk probing + stopping playback), relocation DAG assembly (4 node types), run save, post-save session finalisation. Describing it needs six "and"s.
   Fix: keep Confirm + Save + Finalise; extract relocation planning/submission (finding 4) and push rebaseline into the session (finding 5). Size M.

4. C/D - Relocation DAG is built in the editor save, in the wrong folder. `AlbumSaveWorkflow.cs:192-225`
   Tracks/ knows the node order and parameter types of write-tags, file-copy, pointer-flip and cleanup; those nodes and `AlbumRelocateDescriptorProvider` live in Albums/. `AlbumFolderSyncService.ComputeNewAlbumDirectory` is also used statically here while `IAlbumFolderSyncService` is injected in `SyncFilenamesWorkflow`.
   Fix: `IAlbumRelocationSubmitter.SubmitAsync(RelocationPlan)` beside the relocation nodes; the save workflow only asks for it. Size M.

5. P/U - `TrackEditSession` exposes choreography, not operations; hidden temporal coupling everywhere. `TrackEditSession.cs:205-267`, callers `AlbumMetadataEditorViewModel.cs:129-157,175-184`, `AlbumSaveWorkflow.cs:140-154`, `AlbumEditOperations.cs:106-107`
   - Enter, post-save and adopt-relocation each hand-run subsets of {ResetEditFields, CaptureOriginals, ResetSubscriptions, SubscribeAll, RecaptureTrackState, RaiseDirtyChanged}. `RecaptureTrackState` does not raise dirty; `FolderSyncPending` is a plain property that does not raise either, so callers must remember `RaiseDirtyChanged`. `AlbumSaveWorkflow.cs:262-264` documents the trap in a comment ("flag must already be cleared or the Save button stays on").
   - Order matters silently: `EnterEditModeAsync` sets `EditCollection*` before `IsActive = true` so `SyncCollectionFieldsToSidecars` stays off.
   - `WhenAnyValue` emits on subscribe, so `SubscribeAll` after a save (`:153`) clones a `ProposedSidecar` onto every track; `RunCoordinatorSaveAsync:268-272` then nulls them all. That loop is a workaround for a missing `.Skip(1)`.
   - Class also owns dirty query, baseline, order restore, lock flag, edit->sidecar projection (three copy-pasted lambdas `:271-311`). Fails the "and" test.
   Fix: `session.Begin(collection)`, `session.Rebaseline(name, artist, year)`, `session.End()`; make Recapture/FolderSyncPending raise dirty themselves; `.Skip(1)` on the subscriptions; pull the edit->sidecar projection into one helper. Delete the post-save ProposedSidecar-null loop. Size M.

6. BUG/P - Editor can open already dirty for tracks whose index/disc is outside 1..99. `TrackEditSession.cs:216` vs `TrackViewModel.ResetEditFields` (TrackViewModel.cs:264-268)
   Baseline stores raw `Track.Index.ToString()`; the edit field is `Math.Clamp(Track.Index,1,99)`. An unindexed track (Index 0) reads `"1" != "0"`, so `HasUnsavedChanges` is true on entry and the exit prompt fires.
   Fix: derive the baseline from the same projection as `ResetEditFields` (one `EditFieldsOf(track)` function). Size S. Red-first test per repo rule.

7. P - Three different parse-or-fall-back rules for the same edit field. `AlbumEditOperations.cs:25,24`, `AlbumSaveCoordinator.cs:69,109`
   Index: DB write uses `int.TryParse ? i : 0`; in-memory mirror keeps the old value; sidecar uses `uint.TryParse ? tn : sidecar.TrackNumber`. Disc: snapshot needs `>= 1`, the sidecar subscription (`TrackEditSession:304`) accepts 0. The comment on `BuildSnapshots` ("same ... rules the save uses") is untrue. `TrackSaveSnapshot` also carries raw UI strings (`EditName`, `EditIndex`) into the persistence layer.
   Fix: parse once in `BuildSnapshots` into typed `int Index`/`int Disc` with one fallback; coordinator consumes typed values. Size S.

8. P - `AlbumSaveConflictGate`: a "Confirm..." method that queries, shows a static dialog and mutates. `AlbumSaveConflictGate.cs:54-75`
   `ConfirmNoConflictAsync` reads the version, opens `ConfirmDialog.ShowAsync` (static; the rest of the slice uses `IEditorDialogs`, so this is the one gate that cannot be faked), then silently assigns `album.Version = currentVersion`. It is also a `ReactiveObject` holding the bound notice, and `AlbumPersistenceViewModel.cs:41` `new`s it by hand while its siblings come from DI factories.
   Fix: split `bool IsStaleAsync(album)` (query), the dialog via `IEditorDialogs`, and an explicit `album.Version = ...` at the call site (or `AdoptCurrentVersion`). Keep the notice as the only state. Size S-M.

9. D/I - "Workflow" names three things that are not engine workflows. `AlbumSaveWorkflow`, `WriteTagsWorkflow`, `SyncFilenamesWorkflow`
   In this plugin "workflow" means the durable engine (`WorkflowDefinition`, `IWorkflowEngine`, nodes). These are editor command handlers; `WriteTagsWorkflow` literally submits a `WorkflowDefinition`. A newcomer cannot tell which "workflow" survives a crash.
   Fix: rename to `AlbumSaveCommand`/`WriteTagsCommand`/`SyncFilenamesCommand` (or `...Action`); use `codemod`. Size S.
   Related small duplication: `new WorkflowNodeDefinition(WriteTagsNode.LogicalName, new WriteTagsNodeParameters(id))` is spelled in `WriteTagsWorkflow.cs:53`, `AlbumSaveWorkflow.cs:207` and the ingestion contributor. Add `WriteTagsNode.Definition(AlbumId)` (internal). Size S.

10. C - The Func<> + `ActivatorUtilities` factory web. `ServiceCollectionExtensions.cs:39-59`, `AlbumPersistenceViewModel.cs:33-44`, `AlbumMetadataEditorViewModel.cs:22-31`
    Seven `Func<IAlbumEditorHost, ...>` registrations exist only because every collaborator needs `(host, session, gate)`. Persistence then threads three factories and `new`s the gate. The workflows are otherwise stateless.
    Fix: bundle `(host, session, gate)` as an `EditorContext` and pass it per call (`ExecuteAsync(EditorContext)`); register workflows as plain singletons; delete the factories. Size M.

11. D/U - `AlbumEditOperations` is a junk drawer, and its header comment is wrong. `AlbumEditOperations.cs:12-15`
    Claims "UI-free" but takes `TrackViewModel` and `TrackEditSession` throughout. Five unrelated functions: save snapshots, in-memory mirror, relocation mirror/adopt (called from `TrackListViewModel.cs:658`, not a save path), fingerprint scan inputs/apply (called from `TrackFingerprintViewModel`). `AdoptRelocation` mutates and returns `bool` nobody reads (`TrackListViewModel.cs:658`); `MirrorRelocation`'s bool only feeds it.
    Fix: move each beside its owner (snapshots -> `AlbumSaveRequest.From`; `MirrorRelocation` -> an `Album.AdoptLocationsFrom(snapshot)` method; fingerprint pair -> `TrackFingerprintViewModel`/`FingerprintOutcome`); make adopt return void; delete the file. Size M.

12. P - Playback is stopped before the save is known to succeed. `AlbumSaveWorkflow.cs:181-184`
    `PrepareRelocation` reads like a query but stops playback. On a conflict or failed save the music is already off and no relocation follows. `SyncFilenamesWorkflow.cs:43` repeats the same "stop if this album is playing" check.
    Fix: planning stays pure; `StopIfPlaying(album)` (shared helper) runs just before `SubmitRelocationAsync`. Size S.

13. U/C - `AlbumSaveCoordinator` does four jobs and takes a live aggregate. `AlbumSaveCoordinator.cs:53-143`
    Writes N track sidecars, writes the album sidecar, commits the DB edit, re-indexes search. `AlbumSaveRequest.Album` is a live `Models.Album` used only for `Id` and `Version`; also pulls a pool lookup by hand where `EditorStateLoader` uses `mediaPoolService.Resolve` (two path-resolution idioms in one slice). The Lucene re-index is imperative here while the smart-playlist index of the same album reacts to `AlbumUpdatedEvent` (`AlbumTrackIndexer`), which `SaveAlbumEditAsync` already publishes: two index pipelines with opposite wiring. Track sidecar is rebuilt field by field (`:65-74`) rather than `Clone()` + set, so a new `TrackSidecar` field would be dropped silently.
    Fix: request carries `AlbumId?` + `expectedVersion`; split `SidecarWriter` (tracks + album) from the DB commit; move search re-index to an `AlbumUpdatedEvent` subscriber; use `Sidecar.Clone()`. Size M.

14. U/P - Duplicated "does the folder need to move" rule, with disk IO on the UI thread. `AlbumSaveWorkflow.cs:121-123` vs `:167-171`; IO at `:126`, `:174-176`
    Same name/artist-changed predicate computed twice (against session originals, then against captured originals), `ResolveAlbumDir` + `Directory.Exists` twice, and recursive `EnumerateFiles` on what may be an SMB/NFS pool root, called from a command running on the UI thread.
    Fix: one `RelocationNeed` query computed once up front (off-thread) and reused by the warning and the plan. Size S-M.

15. BUG (race, low-medium) - Stale hydration can overwrite a fresher invalidation. `AlbumTrackStore.cs:85-110`
    The DB read happens outside the lock; if `AlbumUpdatedEvent` evicts between read and `Insert`, the stale `full` is cached until the next event. Related: the hydrated `Album` is one shared mutable instance (the editor mutates it in place before saving, finding 2), so an abandoned/failed edit leaks into every consumer.
    Fix: per-id generation counter bumped by `Cache`/`Remove`/`Invalidate`; insert only if unchanged. Size S.

16. D/U - `Tracks/` is a grab-bag; two different "indexes" share one vocabulary. `Tracks/` (whole folder), `AlbumTrackIndexer.cs`, `AlbumFacetMapper.cs:18`
    The editor pipeline, the track source/store, the smart-playlist facet projection, release matching and fingerprinting all live in one folder and one `AddTrackServices`. `AlbumTrackIndexer` feeds the smart-playlist facet index but the plugin also has a Lucene search index; the name does not say which. The album `SourceId` constant lives in a *mapper* (`AlbumFacetMapper.Source`) and `AlbumTrackSource.SourceId` borrows it.
    Fix: sub-folders `Editing/`, `Source/`, `SmartPlaylistIndex/`; rename to `SmartPlaylistFacetIndexer`; move the constant to `AlbumTrackSource.Id`. Size S (folder move + rename, no behaviour change).

17. U/I - `AlbumMetadataEditorViewModel`/`AlbumPersistenceViewModel` keep duplicate state and logic the session should own.
    - `IsActive` exists on both VM (`:55-63`) and session; folder sync is two flags, `EditSession.FolderSyncPending` + `Persistence.FolderSyncRequired` ("clears both", `AlbumPersistenceViewModel.cs:91-96`).
    - `LoadSavedStateAsync` (public on Persistence, `:101`) is called only by the editor on entry: it is the load path living on the "write surface".
    - Sidecar->session field mapping in `OpenAlbumSidecarEditor` (`:105-117`) re-derives the year with `[..4]`, as `AlbumReleaseMatcher` does twice.
    - `Deactivate()` (`:89`) flips `IsActive` but leaves the old tracks' subscriptions alive until the next enter.
    - `UnsavedChangesDialog.ShowAsync()` static (`:168`), again bypassing `IEditorDialogs`.
    Fix: single `IsActive` source (session), derive `FolderSyncRequired` from the session, move load into the editor, `Deactivate` -> `session.End()`. Size M.

18. U/P - `EditorStateLoader.LoadSavedStateAsync` loads, mutates the session and answers a question. `EditorStateLoader.cs:25-60`
    Returns "folder out of sync" as a side-channel of a method named Load, while writing `session.OriginalAlbumSidecar` and each `vm`. The expected-folder computation duplicates `AlbumFolderSyncService`'s knowledge (artist/album sanitising) and reads `album.MediaPool` where `ResolveAlbumDir` uses the service.
    Fix: `LoadAlbumSidecarAsync` (returns), and `IAlbumFolderSyncService.IsFolderOutOfSync(album)` (query) in the folder-sync service. Size M.

19. I - `SyncFilenamesWorkflow` rough edges. `SyncFilenamesWorkflow.cs:61-64,76`
    Uses `ConfirmAsync("Rename Failed", ..., "OK")` in a loop (N modal dialogs; `IEditorDialogs.AlertAsync` exists and is used by the save). Sets live `vm.Track.FilePath = absPath` (absolute) while the DB gets relative paths and `MirrorRelocation` writes relative ones: unverified whether the in-memory convention is meant to be absolute here. No try/catch, unlike the save.
    Fix: one `AlertAsync` listing failures; confirm which path form the live track holds and use it consistently. Size S.

20. I/C - `AlbumReleaseMatcher` is a pure function bag behind an interface with one impl and no fake. `AlbumReleaseMatcher.cs:10-24`, sole consumer `TrackFingerprintCoordinator:53`
    Per repo rules, trim interface members/types nothing polymorphic consumes. `ResolveGenres` nested ternary reduces to `recording.Genres.Count > 0 ? recording.Genres : releaseGroupGenres`; `FindAssignedRelease` is a one-liner; `FindCandidateReleases`'s `seen` + tuple-dictionary dance is a `SelectMany(r => r.ReleaseCandidates.DistinctBy(id)).GroupBy(id)`. It belongs with the fingerprint slice.
    Fix: static class in the fingerprint area, no interface, simplify the two methods. Size S.

21. I - `AlbumTrackSource`/`AlbumTrackStore` small items. `AlbumTrackSource.cs:34-41 vs 93-100`, `:15`; `AlbumTrackStore.cs:16,42-51`
    The TrackId parse loop is pasted twice; both classes are `internal class` (unsealed, no subclass); the `AlbumsAddedEvent` handler inlines what `Cache` does for single albums. `ResolveManyAsync` mutates the detached entity (`AlbumName`, `FilePath`) it returns as `ITrack`, which is surprising for a "Resolve".
    Fix: `ParseIds` helper, `sealed`, `Cache(IEnumerable)` shared. Size S.

22. I (nit worth one line) - `WriteTagsNodeParameters` doc carries architecture-history section refs ("§17.2 R1", "§7"). `WriteTagsNodeParameters.cs:10-19`. Keep the *why* (internal + ingestion contributor), drop the section numbers. Size S.

## Themes
1. The edit session has no operations of its own (begin/rebaseline/end), so every caller re-runs a fragile 4-6 step choreography, and the save workflow rebaselines before persisting; this is the root of findings 2, 5, 6, 17.
2. Persistence reliability gaps hide behind friendly structure: the coordinator ignores non-Conflict failures and three parse rules disagree (findings 1, 7); fix these first, red-first.
3. Folder `Tracks/` mixes five domains and "Workflow" means two things; relocation DAG, folder-sync rules and the album source id each sit in a neighbour's file (findings 4, 9, 16, 18). The node-params rule itself is respected.

# Slice: tracks-ui

# Albums.Plugin / Tracks (UI half) — CUPID review

Root: Plugins/Feature/Albums.Plugin/Tracks (all paths below relative to it). Ranked by cost to the next reader.

## 1. Dead code: the whole fingerprint-match dialog (D/U, S)
- FingerprintMatchDialog.axaml, FingerprintMatchDialog.axaml.cs:14, FingerprintMatchDialogViewModel.cs:7, and TrackReleaseChoiceViewModel.cs:26 have no consumer anywhere in the repo (grep across *.cs/*.axaml: zero references outside themselves). The live flow uses AlbumPickerDialog.
- The only live type in TrackReleaseChoiceViewModel.cs is `ReleaseCandidateItemViewModel` (line 7, used by AlbumPickerDialogViewModel) — the file name lies about what it holds.
- Fix: delete the 3 dialog files + TrackReleaseChoiceViewModel; move ReleaseCandidateItemViewModel beside AlbumPickerDialogViewModel. Also `TrackFileInfo.Duration` (TrackFileInfo.cs:11, computed at AudioFileProbe.cs:106) is never read by the dialog or VM: delete it. (Reader inherits a "per-track release choice" feature that doesn't exist.)

## 2. TrackListViewModel is a god class (U, L)  TrackListViewModel.cs
681 lines, ~9 jobs: header/collection state (:176-242), row factory with per-row command/persistence wiring (:305-355), reorder commands (:244-259, :357-379), open-album hydration (:439-468), live reload (:501-607), album-event mirroring incl. relocation adoption and genre publish (:630-681), artwork-flash filtering (:389-417), playing-row selection (:474-496), the IAlbumEditorHost seam, and a modal dialog (:316-326).
- Fix: (a) extract a `TrackRowFactory` (CreateTrackViewModel + rating/favourite write-back + commands) taking the services it uses; that removes 5 of the 14 ctor dependencies (rating, favourite, loudness, sidecar, mediaPool, badge). (b) merge LoadTracksAsync/ReloadOpenAlbumAsync (finding 3). (c) move the AlbumUpdatedEvent field-mirroring into AlbumEditOperations next to AdoptRelocation. Size L, do (b) first.

## 3. Two copies of "swap in hydrated album" — and the copy that matters has no staleness guard (BUG + U, M)
- :443-467 (first open) and :581-606 (reload) both do: MediaPool carry-over, SelectedTrackCollection = hydrated, _trackSubscriptions.Clear, Tracks.Clear/AddRange(CreateTrackViewModel…), RebuildItems, selection reset. They already differ by accident (reload calls SyncCollectionHeader, load doesn't; reload never sets TracksOpacity).
- BUG :581-606: after `await _trackStore.GetHydratedItemAsync` the OnUi lambda assigns SelectedTrackCollection = hydrated unconditionally. LoadTracksAsync (:445) re-checks `SelectedTrackCollection?.CollectionId` after its await; the reload does not. If the user opens another album while a reload is in flight, the old album's rows land under the new album's header, and context actions/play indices point at the wrong collection (the same class of failure the :583-587 comment describes). Also LoadTracksAsync is `FireAndForget.Run` (:296) so it is NOT on the bus lane and can interleave with the lane's reloads.
- Fix: one private `ApplyHydrated(Models.Album hydrated)` guarded by `if (SelectedTrackCollection?.CollectionId != hydrated.CollectionId) return;`, called from both; route ShowCollection's load through the same serial gate.

## 4. Unhandled exceptions escape the fingerprint scan (BUG, S)  TrackFingerprintViewModel.cs:41, :96-139
RunAsync catches only OperationCanceledException. A network/MusicBrainz failure in IdentifyTracksAsync, a dialog failure, or `trackPaths.ToDictionary` (:109, throws if two rows share a file) propagates out of a ReactiveCommand whose type is `ICommand` (:45) — so no caller can subscribe ThrownExceptions, and ReactiveUI's default handler takes the exception to the UI scheduler (app-level crash path). The project's own convention elsewhere is `ThrownExceptions.Subscribe(ex => _logger.LogUiOperationFailed(...))` (TrackListViewModel.cs:334).
- Fix: expose RunCommand as ReactiveCommand<Unit,Unit> (or catch in RunAsync) and log via LogUiOperationFailed / surface a friendly error. Red-first test: fake ITrackIdentificationService that throws.

## 5. Modal dialogs are reached through statics, bypassing the seam that already exists (C, M)
IEditorDialogs (IEditorDialogs.cs:10) was introduced precisely so workflows are testable, but only Confirm/Alert go through it. Statics still called from view models: AlbumPickerDialog.ShowAsync (TrackFingerprintViewModel.cs:234), TrackInfoDialog.ShowAsync (TrackListViewModel.cs:325), UnsavedChangesDialog.ShowAsync (AlbumMetadataEditorViewModel.cs:168; Metadata/AlbumSidecarEditorViewModel.cs:97; Metadata/TrackSidecarEditorViewModel.cs:117), ConfirmDialog.ShowAsync directly (AlbumSaveConflictGate.cs:62, beside a workflow that already has `dialogs`). Consequences: PickWinnerAsync and the unsaved-changes guard cannot be unit-tested, and the row "info" command can't run headless.
- Fix: add `PickReleaseAsync(...)`, `ConfirmLeaveAsync()`, `ShowTrackInfoAsync(...)` to IEditorDialogs (one adapter, which already exists); inject it into TrackFingerprintViewModel/TrackListViewModel/the sidecar editors. Size M. (Mind the "port with one adapter" rule: this one earns it as a test seam, and the substitute already exists in Tests/EditorWorkflowTestDoubles.cs.)

## 6. Dialog show-boilerplate copy-pasted (U, S)
The "resolve MainWindow owner → ShowDialog(owner) else Show + TaskCompletionSource" block is in ConfirmDialog.axaml.cs:61-72, UnsavedChangesDialog.axaml.cs:26-37, AlbumPickerDialog.axaml.cs:33-44, FingerprintMatchDialog.axaml.cs:29-40, TrackInfoDialog.axaml.cs:33-46 (25 copies repo-wide: `grep -rn "ShowDialog(owner)"`). EditorDialogs.AlertAsync (IEditorDialogs.cs:28-32) is the odd one out: with no main window it silently drops the alert while its sibling ConfirmAsync falls back to a free window (P).
- Fix: `WindowDialog.ShowModalAsync()` (Aurena.UI/Common, shared) used by all; AlertAsync uses it too.

## 7. TrackViewModel carries five roles (U / P, M)  TrackViewModel.cs
Row display (Rating, IsFavourite, Loudness, Format, IsBreathing), edit buffer (EditName/EditIndex/EditDiscNumber, ResetEditFields), sidecar diff (:165-219), fingerprint scan state (7 members :132-163, with FingerprintRecording/ChosenRelease as bare mutable fields), and context actions. Specific smells:
- :118-131, :221-231: four ICommand properties default to a no-op `ReactiveCommand.Create(() => {})` and are replaced by TrackListViewModel after construction (TrackListViewModel.cs:313-326). A row built anywhere else (tests, a future caller) silently does nothing — temporal coupling (P). Take the commands in the constructor/init, or have the row raise intent events the list handles.
- :95-101 and :109-115 duplicate the same clamp-to-1..99 parser; :102/:116/:267-268 repeat `Math.Clamp(x,1,99).ToString()`. One `ClampedNumber(string)` helper.
- :195-215 HasSidecarChanges is field-by-field comparison logic that belongs on TrackSidecar (e.g. `DiffersFrom`), where the sidecar editor can reuse it.
- :253-262 ApplyMbRecordingId mutates the live AlbumTrack entity from a view-model method; the caller should write the model, the row should just refresh.
- Fix: peel the fingerprint state into a `TrackFingerprintState` sub-object bound as `Fingerprint.*`; the rest can wait.

## 8. Dual identity indices leak through the list VM (P, M)  TrackListViewModel.cs:131-159, :480, :598
SelectedTrackIndex vs SelectedItemIndex (disc-header-inclusive) plus the `_selectedTrackIndex = int.MinValue` trick (:480, :598) "so the setter always fires". Two index spaces, a sentinel written to a backing field to defeat the equality guard, and TrackItemsBuilder.TrackIndexToItemIndex/ItemIndexToTrackIndex doing O(n) scans on every getter. A reader cannot tell which index a method wants.
- Fix: a tiny `ItemsMap` value (built once in RebuildItems) with `ToItem(trackIdx)/ToTrack(itemIdx)`; make "re-assert selection" an explicit RaisePropertyChanged(nameof(SelectedItemIndex)) instead of a sentinel. Move the two converters out of the static builder (Build/IsMultiDisc are the builder's real job: TrackItemsBuilder.cs:39-77).

## 9. Probe: no seam, two format maps, and an http bug (C / BUG, S-M)
- AudioFileProbe is a static class on live GStreamer; TrackInfoViewModel.cs:86 calls it directly, so the VM cannot be tested without GStreamer. Fix: `Func<string, TrackFileInfo?>` or small `IAudioFileProbe` injected (default adapter = AudioFileProbe). It also takes `TrackViewModel` in the ctor (:8) only to read `Track.Name` — pass the name string.
- ProbeFormatNames.cs:7-9 openly admits "two maps for one fact" with PipelineSourceFormat (transport strip). Adding a codec means editing both and remembering. Fix: one shared codec-identification table keyed by caps name, with the audio-codec-prose matcher as a second lookup into it (M).
- BUG AudioFileProbe.cs:93: `new FileInfo(filePath).Length` for the bitrate fallback. ToUri (:114-119) explicitly supports http(s) podcast enclosures, but for those `filePath` is a URL, so FileInfo throws and the blanket `catch` (:108) returns null — the dialog says "inspection failed" for a file the discoverer read fine. Fix: only use file length when the path is local; otherwise leave bitrate 0. Also `catch { return null; }` swallows every cause with no log.

## 10. TrackInfoViewModel / TrackInfoDialog (I, S)
- TrackInfoViewModel.cs:23-32,61-80 are presentation formatting ("—" placeholder repeated 12 times); fine as VM but extract `OrDash(string?)` to stop the repetition.
- TrackInfoDialog.axaml.cs:23 `_ = vm.StartInspectionAsync()` from OnLoaded: it swallows nothing (VM catches) but the VM's own catch (:90) is a bare `catch` that hides probe exceptions as "failed" with no log.
- StartInspectionAsync is a command-shaped public method called by the view; make it a ReactiveCommand run on activation, or keep the VM self-starting.

## 11. IAlbumContextAction lives in the wrong folder (D, S)  IAlbumContextAction.cs
It is the album-menu contribution contract (consumers: Albums/AlbumGridItemViewModel.cs:45, Albums/ServiceCollectionExtensions.cs:42; implementers: Tools/DurationFix, Tools/MergeAlbum), nothing to do with Tracks. Its Order comment (:11-13) hard-codes the numbers of other plugins' items ("Merge ~40, Fix durations ~60") — a comment that rots the first time one moves. Fix: move to Albums/ and drop the roll-call from the comment.

## 12. IAlbumEditorHost leaks list internals (C, M)  IAlbumEditorHost.cs
One implementer (TrackListViewModel), five consumers (workflows, persistence VM, fingerprint VM, editor). It exposes the mutable ObservableCollection<TrackViewModel>, plus RebuildItems/SyncCollectionHeader/ResortTracks as commands the editor must remember to call in the right order after mutating Tracks (temporal coupling, P). TrackListViewModel also keeps RebuildItems/SyncCollectionHeader/ResortTracks public only to satisfy it. Fix: expose `IReadOnlyList<TrackViewModel> Tracks` plus intent-named operations (`ApplySavedOrder()`, `RefreshHeader()`) that do the rebuild themselves; drop the separate RebuildItems from the seam.

## 13. TrackListViewModel small items (P/I)
- :112 and :312 each build the same `notLocked` observable (one per row = N pipelines subscribing to the same property). Create once as a field and pass to the row factory.
- RenumberCommand (:113) is enabled whenever not locked, i.e. also outside edit mode; ResortTracksCommand (:114-117) also requires edit mode. Inconsistent enablement — presumably the buttons live only in the edit footer, but the command contract should say so.
- :381-384 BackToAlbums is a one-line wrapper over NavigateBackToMediaPanels used twice; inline.
- :389-417 two near-identical flash handlers differing only in how the album id is derived: one `FlashIfOpen(AlbumId)`.
- :218-229 comment "Items list for UI binding" etc. fine, but :519-526 ShowsTheSameTracksAs has its doc comment above the *wrong method* (":518 Re-hydrates and rebuilds…" sits above the predicate; the reload method at :542 carries a different one). Reader mismatch; swap them.

## 14. Code-behind (I, S) — mostly fine
TrackView.axaml.cs and TrackListView.axaml.cs are gesture glue (RowReorderGesture, ListReorderPreview, DragHelper), views may use Dispatcher.UIThread, and the reorder decision itself is delegated to the VM (MoveTrackTo). Only nits worth acting on: TrackListView.axaml.cs:83-89 sets the "group-header" class from code-behind on container prepare — a ListBox item-container style keyed on the data type would remove the handler; TrackView.axaml.cs:25 stores a PointerPressedEventArgs across events (kept alive only to hand to DragHelper). No VM work found in code-behind.

## 15. UI-thread marshalling: clean in this slice
OnUi/RunOnUi is used in every bus handler in TrackListViewModel; TrackFingerprintViewModel marshals per-result writes with OnUi (:190). The one place worth a second look is TrackFingerprintViewModel.RunAsync's `finally` (:126-138): it writes row flags after awaits that may resume off the UI thread if IdentifyTracksAsync uses ConfigureAwait(false) (unverified); wrap in OnUi if so.

## Themes
1. TrackListViewModel is the gravity well: hydration is written twice (one copy unguarded — BUG), row wiring, reorder, album mirroring and a dialog all live in it; extract the row factory and unify the swap-in path.
2. Ports exist but are bypassed: IEditorDialogs covers 2 of 7 dialog call sites, the probe and release picker are static, and IAlbumEditorHost exposes mutable internals — test seams and the real seam disagree.
3. Dead and misplaced code (FingerprintMatchDialog + TrackReleaseChoiceViewModel, TrackFileInfo.Duration, IAlbumContextAction, 25 copies of the dialog show-boilerplate) is what a newcomer trips on first; delete before refactoring.

# Slice: scan-metadata

# Albums.Plugin CUPID review: slice `scan-metadata` (MediaScan/, Metadata/)

Paths relative to Plugins/Feature/Albums.Plugin. Ranked by how much each hurts the next reader. S/M/L = fix size.

## Ranked findings

1. **C/D (anti-corruption, the headline)** TagLib has no boundary. Three independent readers: `MediaScan/TrackScanService.cs:323-346` (closure assigns four captured mutable locals from `TagLib.File`), `:477-498` (a second closure re-reads the same files for the album baseline), `MediaScan/TrackIdentificationService.cs:323-357` (`ReadCurrentTags`, builds `TrackTags`), plus the writers in `AlbumTagWriter.cs`. They open files differently (`ReadOnlyFileAbstraction` vs bare path), derive artist differently (`GetLikelyArtist` vs `FirstAlbumArtist ?? FirstPerformer`), and `ReadTagsWithTimeoutAsync` (`:585`) hands a raw `TagLib.File` to a callback so every caller does its own translation. `TrackScanService` imports `TagLib`, `TagLib.Id3v2`, `TagLib.Mpeg4`. Fix: one `ITagReader.ReadAsync(path, ct) -> EmbeddedTags` (immutable record: title, album, artist, year, track, disc, mbid, genres, duration, `Loudness?`), owning the timeout, the read-only abstraction, `GetLikelyArtist`, and `ReadITunNorm`/`LoudnessTags`/`SoundCheck` (which are already TagLib translators sitting loose in MediaScan/). `TrackTags` is nearly that record already. Scan, identification and album-baseline all consume it. Size: M.

2. **BUG** `MediaScan/AlbumTagWriter.cs:114` `dbAlbum.Tracks.FirstOrDefault(t => t.FilePath == fileName)` with comment "DB tracks store filename only". `AlbumTrack.FilePath` is pool-relative (`TrackScanService.cs:285,302`, `Data/Models/AlbumTrack.cs:61`). Any track in a sub-folder (CD1/01.flac) never matches, so its edited name/index is written to the file but not the DB, and the `verified.Count == TrackUpdates.Count` album-level update still runs. Also the write doesn't refresh `FileModifiedTicks/FileSizeBytes`, so the next scan sees a changed file and re-reads (fine) but, because the track sidecar is authoritative (`TrackScanService.cs:378-381`), may revert the edit if the sidecar wasn't updated by the caller (unverified: I did not trace the UI path that publishes `SaveTrackTagsRequestedEvent`). Fix: red-first test with a sub-folder track; match on `pool.ToRelative(update.FilePath)` (or carry `TrackId` in `TrackTagUpdate`, per the carried-identity preference). Size: S.

3. **BUG** `MediaScan/TrackScanService.cs:585-599,348-351` the 10 s tag-read timeout does nothing once TagLib is running: `Task.Run(action, token)` only checks the token before starting; cancellation never interrupts a running delegate, and `File.Create` is not cancellable. Worse, a user cancel (the caller's `ct`) that lands before the delegate starts surfaces as `OperationCanceledException` and is reported as "Timed out reading tags ... file skipped" (`:350`) and then the scan carries on to the sidecar and album update instead of stopping. Fix: distinguish `ct.IsCancellationRequested` (rethrow) from timeout; for a real timeout use `Task.WaitAsync(timeout)` and abandon the read (document that the thread leaks). Size: S.

4. **U/P** `MediaScan/TrackIdentificationService.cs` is a grab-bag misnamed for what it holds. Describing it needs three "and"s: it (a) identifies files (fingerprint/tag/sidecar cascade, `:214-313`), (b) persists album edits under optimistic concurrency (`SaveAlbumEditAsync` `:136-212`, `UpdateTrackDetailsAsync`, `UpdateTrackFilePathsAsync`, `GetAlbumVersionAsync`, `ReconcileAlbumAsync`) and publishes `AlbumUpdatedEvent`, and (c) is a pass-through facade for `IMetadataManagementService` (`ClearCache`, `GetFirstReleaseDateAsync`, `GetCachedReleaseGroupGenres`, `:93-103`). Consumers of (b) are `AlbumSaveCoordinator` and `AlbumPointerFlipNode`, not identification. Fix: move (b) to an `AlbumEditStore`/repository-side service, delete (c) and let `TrackFingerprint*` take `IMetadataManagementService` directly; what remains is `TrackIdentifier`. Size: M.
   - Sub-bugs in the same file: `:207-211` a generic `Exception` on save returns `AlbumUpdateOutcome.NotFound` (a lie; the album exists) and the caller cannot tell a failed save from a deleted album. `:125-128` a stale XML doc ("Reads sidecars ... aggregates genres") sits on `GetAlbumVersionAsync`. `:129` `ct` unused. `:294` user-facing message says "run: sudo apt install libchromaprint-tools" on every OS, while `FpcalcService.cs:88` already knows the macOS hint. Size: S each.

5. **U/P** `MediaScan/TrackScanService.cs` decides what AND translates AND does IO (611 lines, ~7 jobs): directory walk (`:59-99`), album resolve/mutate (`:203-273`), per-track skip decision + TagLib read + sidecar baseline + sidecar-over-tag precedence + EF row mutation (`:275-427`), loudness persistence (`:429`), album-baseline voting (`:444-549`), TagLib ID3/MP4 plumbing (`:554-583`). Fix: extract (1) `ITagReader` (finding 1), (2) a pure `AlbumSidecarBaseline.From(IEnumerable<EmbeddedTags>, folderName, fallbackArtist)` holding `Majority`/`MajorityValue`/genre ranking (pure and trivially testable; today untestable without audio files), (3) a pure `TrackMetadata.Merge(tags, sidecar)` for the precedence rules at `:370-396`. `TrackScanService` then only orchestrates. Size: M-L.

6. **P** `MediaScan/TrackScanService.cs:25-51` the scan API reports through mutable accumulators the caller passes in (`List<Album> newAlbums`, `List<string> errors`) and takes `IAlbumRepository` + `IUnitOfWork` on every call (8-9 params), with `ScanProgressReporter` a record of two `Action`s. Outcome is invisible in the signature. Fix: return a `ScanOutcome(NewAlbums, Errors)`; inject a scope factory or a `ScanSession` holding repo+uow. Size: M (touches coordinator and rescan/rip/merge callers).

7. **P** `MediaScan/TrackScanService.cs:203-273` `ResolveAlbumAsync` reads like a query but mutates the album (`Year`, `MbReleaseGroupId`, `Genres`, `DateAdded`). Name/artist from a changed sidecar are applied only to a *new* album (`:243`), while year/genres are re-applied every scan, so sidecar "authority" is inconsistent per field. `:252` sets `album.Year = year` unconditionally, so an existing album with a year gets reset to 0 whenever the sidecar has no parseable date. Fix: split `FindOrCreate` from `ApplySidecar` and decide per field. Size: S.

8. **BUG (durability)** `Metadata/SidecarService.cs:62-66,112-117` sidecar writes are `File.Create` + stream serialise, i.e. truncate in place. A crash/kill mid-write leaves an empty/partial file; `ReadAsync` then logs a warning and returns null (`:49-55`), and the next scan rewrites a baseline from tags (`TrackScanService.cs:357-368`), silently dropping the user's edits. The sidecar is documented as the authoritative store. Fix: write to `*.tmp` then `File.Move(overwrite)`. Size: S.

9. **P** `Metadata/MetadataManagementService.cs:180-196` a failed MusicBrainz lookup is cached as `null` for the session (`MusicBrainzClient.GetRecordingAsync` swallows every exception to `null`, `:68-72`, and the service stores it: `_recordingCache[id] = recording`). One transient network error makes that recording "no match" until `ClearSessionCache`. The client can't distinguish not-found / transport error / bad payload. Fix: client returns a tri-state (found / not-found / failed) or throws a domain `MusicBrainzUnavailableException`; cache only found/not-found. Size: S-M. (Same swallow-to-empty shape in `GetReleaseGroupAsync`, `SearchRecordingsAsync`, `AcoustIdClient.cs:71-75`: callers can't tell "no results" from "service down", so the UI says "No match found in AcoustID or MusicBrainz" when offline, `TrackIdentificationService.cs:299`.)

10. **D** `Metadata/SidecarService.cs:78-90` `ReadAsRecordingAsync` fabricates a `MusicBrainzRecording` from a sidecar (empty artist/album, year 0, `Confidence` from the file). `Metadata/MetadataManagementService.cs:151-160` `IdentifyByTagsAsync` fabricates one too (empty id, hard-coded `Confidence 1.0`), which `TrackIdentificationService.cs:308` then reports as `Matched` for any non-empty search result. A sidecar and a tag guess are not MusicBrainz recordings; the type is used as a universal "identification result" and sentinel values carry meaning. Fix: a domain `IdentifiedTrack`/`TrackMatch` with an explicit `Source` (Sidecar | Tags | Fingerprint) and nullable confidence; `MusicBrainzRecording` stays the client's output. Size: M.

11. **U** `Metadata/MetadataManagementService.cs` is "Management" (vague) and does orchestration + session caching + scoring maths (`CombinedScore`, `AdjustedConfidence`, `TokenOverlap` `:220-272`) + holds the `TrackTags` / `IdentificationResult` / `IdentificationStatus` types (`:275-305`, the wrong file). Fix: extract a pure `MatchScorer` (heavily test-worthy, currently only via mocks of both clients); rename to `RecordingIdentifier`; give the types their own files. `TrackTags.MinimumConfidence` (`:284`) is a policy threshold riding on tag data; pass it where it is compared. Size: M.

12. **C (misplaced translation)** `Metadata/MusicBrainzClient.cs` is mostly right (DTOs nested and internal, translation in `ParseReleaseCandidate`/`ExtractReleaseInfo`/`BuildArtistCredit` beside the client), but: (a) names lie, translated outputs are called `Dto` (`MbReleaseGroupInfoDto` `:457`, `MbExtractedReleaseDto` `:378`, `AcoustIdMatchDto` `AcoustIdClient.cs:91`) while only the nested `Mb*Dto`s are wire shapes; (b) the translator returns domain types from `Data.Models` (`ReleaseCandidate`) so the client depends on the persistence namespace; (c) URLs hard-coded (`:41,78,116,165`), so it can't be pointed at a test double with real HTTP; (d) year-prefix parsing (`:304`) is duplicated in `TrackScanService.cs:229`, `AlbumTagWriter.cs:152`, and `MetadataManagementService.cs:52`. Fix: rename domain-facing records (`ReleaseGroupInfo`), move to a `ReleaseDate.YearOf(string)` helper, base address on the named `HttpClient`. Size: S.

13. **D/C** Metadata -> Tracks reverse dependency. `Metadata/AlbumSidecarEditorViewModel.cs:8` / `TrackSidecarEditorViewModel.cs:8` import `Albums.Plugin.Tracks` and the track editor takes and mutates a `TrackViewModel` (`:83-107`, sets `OriginalSidecar = saved.Clone()` which also erases the original-vs-proposed diff the editor exists to show), while `Tracks/*` depends on `Metadata` services. That is a folder cycle. `GetField`/`GenresToString`/`ParseGenres` are duplicated verbatim across the two VMs. Fix: pass edit state in/out via a small `Action<TrackSidecar>` like the album editor already does; share a `SidecarEditorBase` or static helper. Size: S-M.

14. **U (AlbumTagWriter)** `MediaScan/AlbumTagWriter.cs` is two unrelated classes in one: `SaveTagsAsync` (write tags, verify by re-reading, persist to DB, publish) and `WriteTagsFromSidecarsAsync` (sidecar -> tags), behind two interfaces but one registration trick (`MediaScan/ServiceCollectionExtensions.cs:19-21`). `IAlbumTagWriter.SaveTagsAsync` takes the bus event `SaveTrackTagsRequestedEvent` plus repo+uow as parameters, so a bus message shape is the service's input contract. Fix: split the TagLib write (`ITagWriter.Write(path, TagEdit)` with verify) from the DB persist, which belongs in `AlbumCommandHandler`. Also: `:75-81` the year used for sidecar->tag is `ReleaseDate` (`:152`) but scan reads `OriginalReleaseDate ?? ReleaseDate` (`TrackScanService.cs:226`); the file's Year tag and the DB Year disagree after a write/rescan round trip. Size: M.

15. **C** `Metadata/ServiceCollectionExtensions.cs:28-32` registers rate limiters for iTunes, Deezer and CoverArtArchive, which are artwork concerns; registering the HTTP clients for AcoustID/MusicBrainz here is right. Move the three artwork limiters beside the artwork services. Size: S.

16. **D** Dead / unused API: `ISidecarService.WriteBaselineAsync` and `WriteAlbumBaselineAsync` (`SidecarService.cs:21,25,68-76,120-128`) have no caller in the plugin (grep). `IMetadataManagementService.IsFpcalcAvailable` (`MetadataManagementService.cs:12,35`) has no consumer. `MediaScan/AlbumFolderExclusion.cs` is a one-line wrapper over `MediaScanExclusion.IsExcluded` with a pool-root argument shuffle, and `IsInExcludedFolder` is called from `LoudnessAnalysis` and `Artwork` (outside this slice): it belongs with `FileUtilities`/Core. `File.Create(...) is null` checks (`TrackScanService.cs:592`, `AlbumTagWriter.cs:56,70,185`, `TrackIdentificationService.cs:328`) are dead (TagLib throws on unsupported). Delete (the repo rule: smaller is better). Size: S.

17. **P/U** `MediaScan/TrackScanService.cs:118,444-461` `EnsureAlbumSidecarAsync` re-enumerates `Directory.GetFiles(directoryPath)` and re-filters audio even though the caller already holds `audioFiles` (`:106`); and it runs before the `audioFiles.Count == 0` guard, so every no-audio directory pays a sidecar probe. For a new album every file's tags are parsed twice (baseline vote here, then per track). Fix: pass `audioFiles`; with finding 1 read tags once per file and reuse. Size: S-M.

18. **D (settings)** `MediaScan/MediaScanSettingsViewModel.cs:85-97` persists and publishes `MediaScanSettingsChangedEvent` on every keystroke of the API key and every slider tick. The settings configure the Metadata/AcoustID services but the VM lives in MediaScan/. The other plugins keep credentials in the secret store (`SubsonicSecretKeys`, `PodcastSecretKeys`); the AcoustID key is plain settings. (Unverified whether the secret-store migration meant to include it.) Fix: debounce; move VM to Metadata/; consider `ISecretStore`. Size: S-M.

19. **I (minor)** `Metadata/FpcalcService.cs:52-57` stdout is read to end before stderr is drained (potential pipe deadlock on a chatty failure); `IsAvailable` is mutable state that is `true` until first failure (temporal coupling: callers must call `GetFingerprintAsync` first, `MetadataManagementService.cs:85`). Size: S.

## Not issues (checked)
- `TrackScanService` honours repo write = stage only; commit once per album via UoW; `Detach` after save is explained.
- Events used are domain/integration-classified and carry snapshots (`AlbumSnapshot.From`). `AlbumAddedEvent`/`AlbumUpdatedEvent` publication happens after commit.
- `LoudnessTags` / `SoundCheck` are pure and good translators; they just sit in the wrong place (see finding 1).
- `TrueAudio/` TagLib extension is correctly contained and registered once (`ServiceCollectionExtensions.cs:20`).
- No bus-lane or ViewModelBase marshalling issues seen in this slice's VMs.

## Themes
1. TagLib is an un-translated vendor type used in three readers and two writers; MusicBrainz/AcoustID have a real ACL inside their clients but their failure modes (swallowed to null/empty) leak into caching and UI wording.
2. Two oversized services (`TrackScanService`, `TrackIdentificationService`) each do orchestration + translation + persistence; the pure decision logic (vote, precedence, scoring) is trapped inside them and untestable without files/mocks.
3. Sentinel/lying types and names (`MusicBrainzRecording` for sidecars and tag guesses, `Dto` on domain records, `NotFound` for a failed save, "Timed out" for a user cancel) plus two real bugs (AlbumTagWriter path match, no-op timeout) and one durability risk (non-atomic sidecar writes).

# Slice: artwork-engine-integrations

# Albums.Plugin CUPID review — slice `artwork-engine-integrations`
Folders: Artwork/, Engine/, Integrations/, LoudnessAnalysis/, Search/ (root: Plugins/Feature/Albums.Plugin; paths below are relative to it).
Ranked by how much each hurts the next reader. Size S/M/L.

## Ranked findings

1. **U + C** `Artwork/ArtworkService.cs:24-457`: one class is bus subscriber (ctor subscribes, :47), sweep orchestrator (:53), pool/path resolver, four vendor HTTP clients (CAA release :204, CAA group :222, iTunes :332, MusicBrainz :371, Deezer :418), file writer and event publisher. The four fetchers repeat the same rate-limit -> GET -> parse -> pick -> write -> catch skeleton. Adding a provider means editing the 457-line core. Fix: own an `ICoverArtSource` port (`Task<byte[]?> FindAsync(AlbumQuery, ct)`) with one adapter per provider (each beside its DTO and URL builder), and have the service iterate an ordered list. Keep the service as "find art, store it, announce it". Size L.

2. **BUG** `Artwork/AlbumArtworkCacheService.cs:154-200` (+ :293-325): `PreloadArtwork` inserts an entry that starts at `ReferenceCount = 1`, owned by nobody. `ArtworkImage` then takes and releases its own ref, so the count never returns to 0. `RemoveUnusedEntries` (:255) and `EvictLruZeroRefToCapacity` (:212) only evict count-0 entries, so every preloaded album is pinned for the session. The `MaxCacheEntries` cap is also defeated when art is refreshed often. A genuine replace (:187-198) also disposes the old bitmap (`replaced?.Dispose()`) while views may still hold it, and the new entry's count ignores the old holders. Their later `ReleaseImage` then decrements the wrong entry. Fix: preload creates the entry at 0 refs, and replacement hands the old bitmap to the eviction path once its refs drain (or swaps with a version token) instead of disposing it. Add a red-first test. Size M.

3. **D + C** `Integrations/Library/AlbumLibrarySource.cs:431-435` (also :16-20): the `ILibrarySource` adapter carries Subsonic client quirks ("Symfonium sends query=%22%22", `*` match-all, `Trim('"','*')`). That is host-consumer shape inside a plugin adapter, so a second consumer of `ILibrarySource` inherits Subsonic's rules, and a plugin removal does not take them away. Fix: have the Subsonic server normalise before calling the port, so the port says "empty query = match all". Size S.

4. **BUG** `Integrations/Library/AlbumLibrarySource.cs:128,151-152,174,63,312` (also :59,304): the case-insensitive matches use `x.Name.ToLower().Contains(lowered)` where `lowered` comes from `ToLowerInvariant()`. EF Core's SQLite provider translates the column side to SQLite `lower()`, which only folds ASCII. A name starting with an upper-case non-ASCII letter ("Édith", "Ørjan") never matches a search typed in any case. Medium confidence, since it depends on the SQLite build having no ICU. Fix: `EF.Functions.Like` (still ASCII-only) or a normalised, lower-cased `SortName`/search column, or use the Lucene index. Size S-M.

5. **U** `Integrations/Library/AlbumLibrarySource.cs:21-498`: 498 lines does four jobs: opening a scope+context ×13, composing queries (`AlbumsWithIncludes`, `ApplyYearRange`, `OrderForPaging`), mapping (`MapSummary`/`MapSong`), and cover-art path resolution. The class also bypasses `IAlbumRepository` and talks to `AlbumContext` directly, so there are two query paths over the same tables. Fix: a `WithContextAsync(Func<AlbumContext,Task<T>>)` helper replaces the 13 scope blocks. Move queries to a `LibraryQueries` static and mapping to a `LibraryMapper`, leaving the adapter as 13 one-line delegations. Size M.

6. **P** `Integrations/Library/AlbumLibrarySource.cs:464-498`: `MapSong` is a "pure" mapper that does file-system I/O (`new FileInfo(path)` per song, bare `catch {}`). A 500-row page becomes 500 stats hidden inside what reads as a projection. List endpoints also `Include(a => a.Tracks)` (:351-357) just to compute count and duration, so a page of albums loads every track entity. Fix: project count/duration in SQL for album lists, and make size an explicit lazy or optional field (or a separate `IFileSizeProbe`). Size M.

7. **C** `Engine/AlbumPcmProvider.cs:21-485`: four jobs in one class: playbin/appsink construction and caps policy (:63-102, :351), the PCM queue with negotiated format (:152-168, :305), source-format sniffing (tags + probe pad + `PipelineSourceFormat`, :365-399), and bus-message dispatch (:405). The source-format part needs no playbin, only tag strings and a caps struct. Fix: extract a `SourceFormatProbe` (holds codec/container tag, probe pad, last-reported, raises `SourceFormatResolved`), leaving the provider as pipeline + queue. Size M.

8. **C + D** `Engine/AlbumMediaPlayerEngine.cs:12,148-158`: `using GstState = Gst.State` puts a GStreamer type in the engine. `AlbumPcmProvider.StateChanged` is `Action<GstState>` (:205), so the engine translates the vendor enum itself. Fix: have the provider raise the engine's `PlayerState`, or a small `ProviderState`, so the only `Gst.*` namespace is the provider (the actual adapter). Size S. The engine's `AlbumPcmProvider` downcasts (:84,95,112,182) also come from the base class only offering `IPcmSampleProvider`. Consider a generic `PcmProviderEngineBase<TProvider>`. Size S-M.

9. **P** `Artwork/ArtworkService.cs:124-131,141-159,240-272`: three entry points behave differently with no name saying so. Only the sweep falls back to the album folder's `folder.jpg` (:124-131, and it duplicates the publish+announce tail). `GetArtwork` (:141) and the `AlbumArtworkRequestEvent` handler (:240) skip that fallback. The event handler has no try/catch, so a sidecar read failure in `GetArtworkCoreAsync` escapes the bus handler (the sweep wraps its call, :133). Fix: fold the folder.jpg fallback into `GetArtworkCoreAsync` and make one `FetchAndAnnounce(album, root)` the shared tail. Size S.

10. **P** `Artwork/ArtworkService.cs:34-51`: the constructor subscribes to the bus (:47) and mutates the injected `HttpClient`'s default headers (:43). The subscription is a construction side effect that is easy to miss and has no unsubscribe. It works only because the service is a singleton that something resolves early. Fix: move the subscription to an `IHostedService`/bootstrapper (or a small `ArtworkRequestHandler` class), and configure the User-Agent where the typed client is registered. Size S.

11. **P** `Artwork/ArtworkService.cs:283-290`: `PrepareForEvent` stuffs a half-built `new MediaPool { RootPath = ... }` into the caller's `Album` (a `[NotMapped]` nav, Album.cs:69) only so `Album.ArtworkPath` (Album.cs:88) resolves for `AlbumSnapshot.From`. A fabricated entity with a default id on an entity that may be tracked is a trap. `GetArtwork(Album)` also mutates its argument. Fix: give the snapshot (or `ArtworkPath`) the pool root explicitly, with no fake pool. Size S-M.

12. **C** `Artwork/AlbumArtworkCacheService.cs:21-325`: one class does path resolution (:91-97, domain/pool), Avalonia decode (`BitmapUtilities`, `Bitmap`), the ref-counted LRU, and a Rx eviction timer on `AvaloniaScheduler`. The LRU/ref-count logic, where bug #2 lives, can only be tested with real bitmaps on a UI scheduler. Fix: extract `RefCountedLruCache<TKey,TValue>` (pure, injectable clock/disposer), leaving the service as path + decode + cache. `TryGetCachedImage` (:60) reads like a query but increments a ref (the name lies); rename to `AcquireIfCached`. It also never disposes on shutdown (no `IDisposable` for the Subject subscription). Size M.

13. **D** `Artwork/AlbumJsonContext.cs:9-14`: the plugin-wide JSON context lives in `Artwork/`, but `Data/Repository/AlbumEntityConfiguration.cs:34`, `Albums/PendingDeletesService.cs:126,138` and `CompiledModels` consume `ListString` from it. The data layer depends on the artwork folder for a `List<string>` serialiser. Fix: move to `Shared/` or `Data/`, and give the three vendor DTOs their own context beside their adapters once #1 is done. Size S.

14. **C + P** `Search/AlbumRemoteSearchProvider.cs:21-86`: one index, two search stacks. The global provider uses `AlbumLibraryQueryService` snapshots (resident, no DB). The remote provider re-queries the DB per hit (`GetAlbumByIdAsync` in a loop, :33 and :56, so N+1, loading each album's tracks). It also loads the albums found by name again for the track hits (no shared cache between the two loops) and ignores its `CancellationToken ct`. `SearchTracks` caps at 20 while `SearchAlbums` is unbounded. Fix: build remote results from the same snapshot store/query service as `AlbumGlobalSearchProvider`, and pass a cap to both. Size M.

15. **U + C** `Search/ISearchService.cs:11-28`: the interface mixes index writes (`Add*/Remove*/ClearIndex`) with queries (`Search*`, `GetIndexedAlbumIds`) plus `IDisposable`, so a picker view model (`Shared/AlbumPickerViewModel.cs:27`) is handed write access to the index. It returns mutable `List<>`. Fix: split `IAlbumSearchIndex` (commands) from `IAlbumSearch` (queries) and return `IReadOnlyList`. Size M. `SearchService.cs:47,82` builds raw `LuceneField`s inside the plugin, and the field-name strings ("Name", "Artist", "Album") duplicate `Config` (:21,25). Fix: constants shared with `Config`. Size S.

16. **P** `LoudnessAnalysis/AlbumLoudnessGroupSource.cs:35-71` (+ `AlbumLoudnessGroups.cs:40,46`): for the per-album path, `ForAlbum` builds a `Label` and the caller strips it with `group with { Label = null }`. That is build-then-undo. If the pool is missing (`GetById(...)?.RootPath` null), `ForAlbum` hands relative paths to the analyser (:40 fallback). Those would fail and the track would be marked terminally Failed (per `LoudnessResume` doc), so it never resumes. Low-medium confidence, since a removed pool is rare. Fix: `ForAlbum(album, root, needsDeep, includeLabel)` and return `Empty` when root is null. Size S.

17. **C (minor)** `Engine/AlbumMediaPlayerEngine.cs:34-35` and `Engine/AlbumEngineContributor.cs:12-16`: `IAudioRuntime` is injected only to be discarded (`_ = runtime`) as an ordering hack. Temporal coupling hidden in a ctor parameter, passed through two classes. Fix: have `IPcmBusFormat`/the engine factory depend on runtime init explicitly (e.g. `runtime.EnsureInitialised()` in `CreateEngine`). Size S. Also `AlbumMediaPlayerEngine.IsPlayableSource` (:144) and `AlbumPcmProvider` ctor (:73-76) each decide what an http/file URI is. Fix: one `PlaybackUri.TryResolve`. Size S.

18. **BUG (low confidence)** `Engine/AlbumPcmProvider.cs:183-203,357-363`: `Seek` clears the queue but never resets `_hasEnded`. A flush-seek after an appsink EOS (pipeline still alive, e.g. repeat-one or a user seek at the very end before the engine moves on) leaves `_hasEnded = true`, so `FillBuffer` reports "ended" the moment the queue is empty, before new samples arrive. Fix: clear `_hasEnded` under the same lock in `Seek` (unless `_hasFailed`). Red-first test with a fake pipeline is not possible today, which is another argument for finding #7.

19. **D (out of slice, confirmed by grep)** `Aurena.UI/IAlbumArtworkCacheService.cs:10` and `Search/AlbumSearchTileArtworkResolver.cs:19`: host-owned UI contracts are named after Albums (`IAlbumArtworkCacheService`, `AlbumIdAndService`, `ArtworkImage.AlbumArtworkCacheService`). This is why retro/podcast tiles get "placeholder backing" rather than a plugin-supplied image. The host port should be "artwork by collection id", with the album cache as one adapter. Size M (host change).

20. **I (minor)** The string "Albums" is repeated for three different meanings (`Integrations/Library/AlbumLibrarySource.cs:26` DisplayName, `Search/AlbumRemoteSearchProvider.cs:19` ProviderName, `LoudnessAnalysis/AlbumLoudnessGroups.cs:47` label source). Fix: one const beside `AlbumFacetMapper.Source`. `Engine/AlbumPcmProvider.cs:338-350` glues two comment blocks that describe different caps rules (`sourceFormat` true vs false), so the comment reads as contradictory. Split it onto the two branches of `RequestedCaps`. `AlbumLibrarySource.cs:110` casts `(Models.AlbumTrack)t` where `AlbumLoudnessGroups.cs:37` uses `.OfType<>`; make `OrderedTracks` typed to avoid the cast. Size S.

## Direct answers to the brief
- **Do the contributed contracts adapt cleanly to host-owned ports?** Mostly yes. Engine (`IEngineContributor`), loudness (`ILoudnessGroupSource`), global search (`IGlobalSearchProvider`) and library source (`ILibrarySource` with neutral `Library*` DTOs) are thin, correctly internal adapters. Leaks: Subsonic query quirks inside `AlbumLibrarySource` (#3), `GstState` in the engine (#8), host UI contracts named after Albums (#19), and the remote search bypassing the plugin's own snapshot store (#14).
- **GStreamer / bitmap types in the core?** GStreamer is confined to `AlbumPcmProvider` plus the `GstState` leak. Avalonia `Bitmap`/`IImage`/scheduler sit in the cache service next to domain path logic (#12). `PipelineSourceFormat` is a clean, pure seam, so use it as the model for #7.
- **Single job per class?** No for `ArtworkService` (#1), `AlbumPcmProvider` (#7), `AlbumArtworkCacheService` (#12), `AlbumLibrarySource` (#5) and `ISearchService` (#15). The loudness and global-search adapters pass.

## Themes
1. The big classes are adapters that also own policy: vendor fetch chains, LRU/ref-count logic and query composition all sit inside one file, so each hides a missing port (`ICoverArtSource`, a cache primitive, a query/mapper split).
2. Host/consumer shape leaks inward at three seams (Subsonic query rules, `GstState`, Album-named UI contracts), and "queries" quietly do side work (file stats in mappers, ref-count on `TryGet`, mutating `Album` in `PrepareForEvent`).
3. The two real correctness risks are cache ref-counting (#2) and ASCII-only SQLite `lower()` (#4). Neither has a test seam today, which is the same extraction work as #12 and #5.

# Slice: data-tools-shared

# Albums.Plugin CUPID review: data-tools-shared (Data/, Tools/DurationFix, Tools/MergeAlbum, Shared/)

Paths relative to Plugins/Feature/Albums.Plugin. Ranked by how much each hurts the next reader.

Checked and clean (no finding): no `public` type anywhere in the slice (public members sit on internal types, so no visibility leak); AlbumRepository has no SaveChanges (stage-only holds); MergeAlbumService touches no DB; DurationFixService owns its scope + IUnitOfWork and commits per track on purpose. AlbumMergeCompletedEvent is deeply immutable (string + id).

## Findings

1. BUG  Tools/DurationFix/FixDurationsDialog.axaml.cs:32-44 — the background `Task.Run` has no try/catch. Any throw from `fixService.FixAsync` (scope resolve, TaskCanceledException from `Task.Run(..., ct)` at DurationFixService.cs:59) is unobserved and `vm.Complete` never runs; Close needs `IsComplete` (FixDurationsViewModel.cs:23) and Cancel only cancels the token, so the dialog is stuck open. Fix: catch, log, and call Complete (or a Failed state) in a finally. S
   Related BUG (DurationFixService.cs:61-66, 82-86): a cancelled probe returns null and is counted and logged as "probe failed"; a cancelled SaveChanges is caught as a failure. Cancel inflates `Failed`. Fix: check `ct` before counting, rethrow/break on OperationCanceledException. S

2. BUG  Shared/AlbumPickerItemViewModel.cs:27 — tooltip hardcodes "Maximum of 6 albums reached" but the only caller passes `maxSelections: 5` (Tools/MergeAlbum/AlbumSearchDialog.axaml.cs:53). Fix: expose the limit from AlbumPickerViewModel and format it. S

3. BUG  Tools/MergeAlbum/MergeAlbumAction.cs:109 — every source track is forced to `DiscNumber = 1` although the loop orders by `t.DiscNumber`; a multi-disc source collapses onto disc 1 and (via sidecar write, MergeAlbumService.cs:119) loses its disc numbers. Targets start at disc 2 (line 122) regardless of source discs. Fix: carry `sc?.DiscNumber ?? t.DiscNumber`, start `nextDisc` at max(source disc)+1. S

4. U/P/C  Data/Repository/AlbumRepository.cs:13-38 — IAlbumRepository is a 22-member bag: entity loads, projections, streaming enumerables, a startup backfill, and per-column track commands (`UpdateTrackDetailsAsync`, `UpdateTrackDurationAsync`, `UpdateTrackFilePathsAsync`). It also exposes EF tracker concepts (`ExpectVersion`, `Detach`) so no non-EF adapter could implement it. Fix: split into AlbumReader (queries) / AlbumWriter (stage commands) / maintenance (backfill, genre index); keep tracker verbs behind the writer or internal to the scan session. L
   Predictability: tracked-vs-untracked is only half named. `GetAlbumByIdAsync` (:83) and `FindAlbumByLocationAsync`/`FindByReleaseGroupIdAsync` track; `GetAlbumByIdReadOnlyAsync`, `GetAllAlbumsAsync`, `GetAlbumsByIds…` do not. A reader cannot tell which they get. Fix: name the tracked ones `LoadForEdit…` (or make no-tracking the default). M
   Several read-only callers use the tracked variant: MergeAlbumAction.cs:57,60, FixDurationsAction.cs:46,91, AlbumPickerViewModel.cs:233. Fix: switch them to the read-only variant. S

5. P/U  Data/Repository/AlbumRepository.cs:44-73, 334-341 — `AddOrUpdateAsync` does five jobs (artist upsert, SortName, track FK stamping, genre-index diff, concurrency-token bump). The bump uses `HasPendingContentChanges`, which scans the WHOLE ChangeTracker (`Entries().Any(...)`), not this album's graph; the comment admits it only works because "the scan detaches each album after its commit". Staging two albums (or any other staged edit) makes an unchanged album look changed and bumps its Version. Fix: scope the check to this album's entries (album, its Tracks, its genre rows), or split `StageAlbum` / `StampVersion`. M

6. C/U  Tools/MergeAlbum/MergeAlbumService.cs:16,28 — the service takes `IReadOnlyList<MergeTrackViewModel>`, a ReactiveUI ViewModelBase; a file-copy service depends on a UI type. MergeAlbumAction.cs:170 also builds that list from `vm.Tracks.OfType<…>()` inside the `Task.Run` worker (MergeAlbumDialog.axaml.cs:35-42), so it reads an ObservableCollection and bound properties off the UI thread. Seven positional parameters. Fix: snapshot on the UI thread into `record MergeRequest(SourceDir, AdditionalDirs, ImmutableArray<MergeTrackPlan> Tracks, Name, Artist, Year)` and pass that. M

7. U  Tools/MergeAlbum/MergeAlbumAction.cs:44-182 — one 140-line `RunAsync` picks albums, loads entities, resolves pool paths, reads sidecars, builds the ViewModel tree, shows the dialog and publishes. The source-track loop (101-112) and target-track loop (136-147) are the same code; `sourceLabel` (114) and `baseName` (153) are the same expression; `AbsPath`/`PoolRoot` local functions (76-84) duplicate FixDurationsAction.cs:55-76. Eight constructor deps. Fix: extract a `MergePlanBuilder` (albums + sidecars -> track items + dirs) and a shared `IAlbumFilePaths.Resolve(album)`; Action only orchestrates. M

8. P/C  Shared/AlbumPickerViewModel.cs:55-65, 199-241 — search pipeline and cost:
   - `.SelectMany(Observable.FromAsync(...))` does not cancel or switch, so a slow earlier search can overwrite a newer one. Use `.Select(...).Switch()`.
   - `SearchAsync` has no catch; a throw terminates the subscription with no OnError handler.
   - `IsLoading` is only set true at construction (:76); later searches show no loading.
   - Empty text loads the whole library WITH tracks (`GetAllAlbumsAsync` = Include Tracks + ArtistRef, :206) and builds a full AlbumSnapshot per album just to show Name/Artist/Year, on every clear.
   - Search hits do N+1 `GetAlbumByIdAsync` (:233) although `GetAlbumsByIdsWithTracksAsync` exists.
   - Uses raw `ObserveOn(AvaloniaScheduler)` instead of ViewModelBase `SubscribeOnUi`/`RunOnUi` (house rule).
   Fix: add an `AlbumSummary` projection query (id, name, artist, year) and use it for both paths; switch + catch. M

9. Dead code (delete)  Change-hygiene: nothing runs these.
   - Data/AlbumSortKey.cs:33-49 `Order(...)` has no caller; its comment says it mirrors the repository for "every path that bypasses the DB", but AlbumsPluginViewModel.cs:363-389 re-implements the sort inline. Three copies of the sort rules (repo `OrderAlbums` :402, this, the VM). Fix: delete `Order`, or make the VM call it. S
   - AlbumRepository.cs:326 + interface :37 `FindByReleaseGroupIdAsync` — only a test calls it. S
   - AlbumPickerViewModel.cs:158-192 `SetResults`, `UpdateResult`, `RemoveResult`, `ClearResults` — no callers. S
   - The single-select mode (`_allowMultiSelect=false`, `SelectedResult`, `_selectedResult`, :86-96, :152) — the only construction (AlbumSearchDialog.axaml.cs:53) passes multi=true. S
   - Optional `ISearchService?`/`IServiceScopeFactory?` ctor args with `!` at :201, :219 — the only caller supplies both; the null branch (:66-69) is dead. S
   - `AlbumSortKey.Articles` (:14) is a public mutable array; make it private. S

10. U/C  Tools/DurationFix/DurationFixService.cs:36-172 — one class does policy (1 s threshold), a hand-rolled GStreamer playbin probe (full decode to fakesink, bus polling, teardown), persistence (scope + repo + UoW) and progress. The probe has no seam, so the loop is only testable with real GStreamer. Input is an anonymous 4-tuple repeated on the interface and the impl. Fix: `IDurationProbe` (adapter around GStreamer) and `record DurationFixTrack(...)`; the service becomes loop + threshold + save. M

11. D/U  Shared/ is a misnomer: its only consumer is Tools/MergeAlbum/AlbumSearchDialog (grep: no other reference), yet it pulls in Search, Data.Repository and Artwork. Fix: move AlbumPicker* under Tools/MergeAlbum (or rename to AlbumMergeTargetPicker) until a second consumer exists. S

12. D  Persistence entities act as the working domain type outside the repository. `Models.Album`/`AlbumTrack` are EF entities AND live play-boundary `TrackCollection`/`ITrack` objects, carrying non-persisted hydrated state (`AlbumTrack.Loudness/Rating/AlbumName/ArtistName/Sidecar`, `Album.MediaPool`, `Album.Artist`). Tools and the picker consume them directly (MergeAlbumAction.cs:52-53, FixDurationsAction.cs:42,87, AlbumPickerViewModel.cs:206-236).
   - Trap: `Album.ArtworkPath` (Models/Album.cs:87-92) is null unless the caller remembered to set `MediaPool`; FixDurationsAction.cs:96-99 does it by hand before building the snapshot.
   - `GetAllAlbumSummariesAsyncEnumerable` (repo :166) returns an `Album` with an empty `Tracks` list that looks loaded.
   Fix: have repository reads return snapshot/summary types for read paths, keep `Album` for the scan/edit lane only. L (cross-slice; sequence after #4)

13. RULE  Tools/MergeAlbum/AlbumMergeCompletedEvent.cs — a domain event, but it lives beside the tool, not in the module's `Events/` folder (CLAUDE.md "Events"; FixDurationsAction already imports Albums.Plugin.Events). Subscriber is in-assembly (Albums/AlbumMediaLibrary.cs:72) so classification is right. Fix: move to Events/. S

14. U  Tools/MergeAlbum/MergeAlbumService.cs:76-101 — two near-identical copy loops (source vs additional tracks; sidecar copy, progress). The only difference is the target file name. Fix: give the track plan a `TargetFileName` (source tracks = original name) and use one loop. S

15. P (medium confidence)  Tools/MergeAlbum/MergeAlbumDialog.axaml.cs:35-52,73 — closing the window mid-merge: `result` is read right after the dialog closes, but the merge is still running in `Task.Run`. If the user closes the window via the title bar, `result` is still null, no AlbumMergeCompletedEvent is published, and the finished `_merged` folder sits unscanned. Also `(uint)(track.TrackNumber ?? 0)` (MergeAlbumService.cs:118) throws OverflowException on a negative NumericUpDown value, mid-copy. Fix: block close while `IsMerging`; clamp or validate in the VM. S

16. P  Data/Repository/AlbumRepository.cs:192-234 — `BackfillGenreIndexAsync` is documented as "self-healing"/"reconciles" but only adds rows for albums with NO index rows (`indexed.Contains`, :219) and drops orphans. An album whose genres changed while rows exist stays stale. The index is a second source of truth next to the JSON `Genres` column. Fix: rename to what it does (`IndexUnindexedAlbumsAsync`) or reuse `SyncGenreIndexAsync` per album. S

17. U (duplication, medium confidence)  The "owner ?? tcs.Show" dialog block is repeated verbatim in MergeAlbumDialog.axaml.cs:58-71, AlbumSearchDialog.axaml.cs:69-82, FixDurationsDialog.axaml.cs:46-57. Fix: one `WindowDialog.ShowOverMainWindowAsync` helper in Aurena.UI.Common (check it does not already exist before adding). S

18. D (low)  Foreign/odd placement in Data/Models: `ReleaseCandidate` + `ReleaseGroupType*` are MusicBrainz vocabulary (belong with Metadata/); `AlbumContextInfo` is a context-menu DTO (belongs with IAlbumContextAction); `AlbumSidecar`/`TrackSidecar` are file-format DTOs, and `AlbumTrack.Sidecar` ([Ignore]d, TrackEntityConfiguration.cs:19) hangs one off the EF entity. Also `AlbumTrack.MediaPoolId` is a required persisted column duplicating `Album.MediaPoolId` that `AddOrUpdateAsync` never syncs (unverified whether any writer keeps it in step). S-M

19. I (low)  FixDurationsAction.cs:55-61 builds throwaway `MediaPool` copies just to read RootPath; the dictionary should be `Id -> RootPath` as in MergeAlbumAction.cs:74. If the pool is missing, `poolRoot` is null and the relative path is probed, so every track "fails" quietly (:63-76). Fix: skip with a clear message. S

## Themes
- The repository does too many jobs and hides tracking/hydration state behind similar names; entities flow out as the working type, so every tool re-hydrates and re-resolves paths by hand.
- Both tools bake UI/GStreamer into the worker (VM into MergeAlbumService, playbin into DurationFixService), and their dialogs have unguarded background tasks, so failure and cancel states are the weak spot (BUGs 1, 2, 3).
- A fair amount of unused surface survives (AlbumSortKey.Order, picker single-select and result mutators, FindByReleaseGroupIdAsync); delete it before any larger refactor.
