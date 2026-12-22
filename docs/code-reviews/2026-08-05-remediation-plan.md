# Aurena — Code-Review Remediation Plan (2026-08-05)

Self-contained work plan from the 2026-08-05 review. Written so it can be executed from a **cold
context** — every item states the file, the defect, the fix, and how to test it red-first.

**Ground rules (from `CLAUDE.md`, apply to every item):**
- **Red-first for every bug fix.** Write a test that reproduces the defect and *fails* against
  current code, confirm it's red, then fix until green. A test that only ever saw green proves nothing.
- Prefer changes that make the codebase *smaller*; when behaviour changes, delete what it orphans.
- `internal` by default; only `public` with a named out-of-assembly consumer.
- ViewModels marshal UI writes through `ViewModelBase` (`OnUi`/`RunOnUi`), never static `Dispatcher.UIThread`.
- British English spelling in identifiers.

Work the items **in the order below** (highest risk first). They are independent — each can land as its
own commit/PR. Run the relevant test project(s) after each.

---

## Item 1 — Serialise podcast listen-state saves (data-loss bug) 🔴 highest priority

**File:** `Plugins/Feature/Podcast.Plugin/Episodes/PodcastDetailsViewModel.cs`
**Sites:** `TogglePlayed` (~:350), `OnPositionChanged` played-threshold (~:415) and progress (~:427),
via `SaveListenStateAsync` (~:450).

**Defect:** each save is fired as an unserialised `_ = SaveListenStateAsync(...)`, and each opens its
**own** DI scope + `IUnitOfWork<PodcastContext>`. Frequent position ticks can therefore commit **out of
order**, persisting a stale position over a newer one — a last-write-loss on user progress. (This is
finding **F7** in `codebase-analysis-docs/CODE_REVIEW.md`.)

**Fix (choose the smaller of these two — prefer A):**
- **A. In-VM single-flight/serial queue.** Give the VM one serial task chain (e.g. chain each save onto
  a `Task _saveTail = Task.CompletedTask` under a lock, or a `Channel<ListenState>` drained by one
  worker) so saves for this VM run one-at-a-time in submission order. Keeps the existing per-save scope.
- **B. Route through the bus.** Publish a `ListenStateSaveRequested` domain event (mark `IAppCommand`,
  it's an imperative) and let a subscriber persist it — the bus already serialises per subscriber. Only
  do this if a save-owning subscriber already fits the module; otherwise A is less machinery.

Coalescing is a bonus, not the requirement — **ordering** is. If you queue, collapse redundant queued
saves for the same `EpisodeGuid` to the latest.

**Red-first test** (`Podcast.Plugin.Tests`): drive two saves for the same episode with an artificially
delayed repository on the *first* call (e.g. a repo test-double that blocks the first `SaveListenStateAsync`
until released), assert the **final persisted** `PositionSeconds` equals the **second** (newer) call's
value. Against current code the delayed first write lands last and clobbers → red. After the fix → green.
Keep `SaveListenStateAsync`'s existing try/catch+log (don't regress error handling).

---

## Item 2 — Guard unobserved fire-and-forget async 🟠

**Defect class:** `_ = XxxAsync()` where `XxxAsync` has no internal try/catch. A throw becomes an
unobserved-task exception that vanishes silently — the exact silent-failure category flagged in the review.

**Fix:** add one shared helper and apply it only to sites that **don't already self-handle**.

Add to `Aurena.UI` (a place both host and plugins reference), e.g. `Aurena.UI/Common/FireAndForget.cs`:
```csharp
// Runs a fire-and-forget task, logging any fault so it can't vanish as an unobserved-task exception.
internal static void Run(Func<Task> work, ILogger logger, [CallerMemberName] string caller = "")
{
    _ = Execute(work, logger, caller);
    static async Task Execute(Func<Task> work, ILogger logger, string caller)
    {
        try { await work(); }
        catch (Exception ex) { logger.LogError(ex, "Fire-and-forget task from {Caller} failed", caller); }
    }
}
```
(If `Aurena.UI` isn't referenced by every offender, put it in a lower shared assembly instead —
verify with the offenders' `.csproj` references before choosing the home.)

**Known-unguarded sites to convert** (audit each before wrapping — skip any that already try/catch to
avoid double-logging):
- `Aurena.App/Hosts/Workflows/WorkflowsHubViewModel.cs:65` — `_ = ApplyRetentionAsync()` (fired from ctor).
- `Plugins/Feature/Album.Plugin/Tracks/TrackListViewModel.cs:248` — `_ = LoadTracksAsync(...)`.
- `Plugins/Feature/Album.Plugin/Tracks/TrackListViewModel.cs:430` — `_ = ReloadOpenAlbumAsync(...)`.

**Already self-handling — leave as-is** (do NOT double-wrap): `SaveListenStateAsync` (after Item 1),
`RunSearchAsync` (CTS + try/catch). UI-animation fire-and-forgets (`SlideIn`/`SlideOut`/`Accordion`/
`FadeSwitchAsync`/`RunFadeAsync`) are cosmetic and self-contained — optional, low value; wrap only if
trivial.

**Test:** light. A focused unit test that `FireAndForget.Run` swallows-and-logs a throwing task (assert
the logger received an error) is enough. The call-site conversions are covered by existing VM tests.

**Note:** the `message-bus-serialization-guard` skill / `BusSerializationGuardAnalyzer` governs
fire-and-forget *inside bus subscribers*. Make sure none of these conversions reintroduce work that
escapes a subscriber's serial lane — if a site is inside an `IMemoryMessageBus` subscriber, the helper is
not a substitute for staying on the lane. Check each offender's class isn't a bus subscriber first.

---

## Item 3 — Keep DB I/O off the WorkflowScheduler admission loop 🟠

**File:** `Aurena.Workflow/Scheduling/WorkflowScheduler.cs`
**Site:** `RunAsync` loop `await OnCancelAsync(...)` (:64); `OnCancelAsync` queued-drop branch (:159–175)
does `await ... SaveChangesAsync` **inline on the single serial loop thread**.

**Defect:** the class contract (its own XML doc) is that the loop owns all scheduling state and applies
each message fast; worker DB I/O runs *off* the loop (`RunWorkflowAsync` already does this). The
cancel-of-a-*queued* workflow path violates that — its DB round-trip stalls admission of every other
workflow until it completes. (Finding **F2**.)

**Fix:** on the loop, do only the in-memory mutation (`_pending.Remove(pending)` and releasing any state),
then **offload** the persist-terminal-state + `statusReporter.Report(...)` to a worker exactly like
`RunWorkflowAsync` (fire it with the same error-logging pattern, no result needed back on the loop unless
a completion message is warranted). The running-workflow branch (:147, just trips the token) already
returns fast and is fine — leave it.

Keep the loop's single-reader invariant intact: don't introduce a second reader; just move the `await`
off the loop.

**Red-first test** (`Aurena.Workflow.Tests`): with `SlotCount` saturated by running workflows, submit a
cancel for a *queued* workflow whose terminal-persist is artificially slow (slow `WorkflowEngineContext`/
save double), and assert a *subsequently* enqueued admissible workflow is admitted **without waiting** for
the slow persist (e.g. it starts within a short bound, or admission happens before the persist completes).
Against current code admission is blocked behind the inline `await` → red. After offloading → green.

---

## Item 4 — Carried per-entry identity for the playing collection (retire the IndexOf TODO) 🟡

**File:** `Aurena.Audio/AudioPlayService.cs`
**Site:** `IndexOf(IReadOnlyList<ITrack>, ITrack)` (:319) + its callers (`OnPlayingCollectionRefreshed`,
around :411), and the `// TODO(entry-identity)` at :317.

**Defect:** after an in-place collection refresh the playing position is *reconstructed* by first-match
`track.Id`. When a collection holds the **same track twice** (a valid case — e.g. a playlist with a repeat),
first-match can resolve to the wrong entry, so playback position jumps to the wrong occurrence. This is the
one acknowledged TODO and it contradicts the project's own principle: **carry authoritative position/id
from the producer, don't re-derive at the consumer** (see memory `prefers-carried-identity-over-reconstruction`).

**Fix (design, then implement):** give collection entries a stable per-entry identity that is *carried*
across a refresh rather than reconstructed. Options, smallest first:
- If `MediaEngineTrackChangedEvent` / the refresh path can carry the **current entry index** (or a stable
  entry token) authoritatively, thread it through so `OnPlayingCollectionRefreshed` matches on that token,
  not a re-scan by id. This is the preferred, principle-aligned fix.
- Only if no carried token is feasible, add a per-entry identity to the collection model and match on it.

Delete the `IndexOf` id-scan and its TODO once the carried path exists (the change should make the file
*smaller*). Confirm no other caller depends on the id-scan behaviour.

**Investigate first (cold-start step):** read `AudioPlayService` around :300–430, the
`OnPlayingCollectionRefreshed` handler, and `MediaEngineTrackChangedEvent` / `TrackCollectionSnapshot` to
see what identity is already available to carry. Pick the option that adds least surface. Respect bus
immutability (`BusEventImmutabilityAnalyzer`/`AUREVT001`) if you touch an event payload.

**Red-first test** (`Aurena.Tests`, audio play service tests): build a collection containing the same
track id at two indices, set the playing entry to the **second** occurrence, trigger an in-place refresh,
assert the resolved playing index is still the **second** occurrence (not the first). Current code resolves
to the first → red. After carried identity → green.

---

## Item 5 — Extract shared drag helper (duplication) 🟢 hygiene

**Defect:** a byte-identical `private static async Task StartDragAsync(PointerPressedEventArgs, DataTransfer)`
(try `DragDrop.DoDragDropAsync(args, data, DragDropEffects.Move)`, catch → `Log.Logger.Warning`) is copied
into **four** view code-behinds, differing only in the log string:
- `Plugins/Core/Playlists.Plugin/TrackList/PlaylistTrackItemView.axaml.cs`
- `Plugins/Core/Playlists.Plugin/Editor/TrackItemView.axaml.cs`
- `Plugins/Feature/RetroFormats.Plugin/Library/RetroTrackItemView.axaml.cs`
- `Plugins/Feature/Album.Plugin/Tracks/TrackView.axaml.cs`

**Fix:** add one helper in `Aurena.UI` (e.g. `Aurena.UI/Common/DragHelper.cs`):
```csharp
internal static async Task StartAsync(PointerPressedEventArgs args, DataTransfer data, string source)
{
    try { await DragDrop.DoDragDropAsync(args, data, DragDropEffects.Move); }
    catch (Exception ex) { Log.Logger.Warning(ex, "Drag-and-drop failed in {Source}", source); }
}
```
Replace each copy's call `_ = StartDragAsync(args, data)` with `_ = DragHelper.StartAsync(args, data,
nameof(ThisView))` and delete the four private copies. Verify each plugin references `Aurena.UI` (they're
UI plugins, so almost certainly yes); if one doesn't, put the helper lower or keep that one copy.

**Test:** none required (pure extraction, no behaviour change). Confirm the solution still builds and the
existing view/drag tests (if any) pass.

---

## Item 6 (optional) — Split SkinService's file-watcher concern 🟢 hygiene, do only if time

**File:** `Aurena.App/Skins/SkinService.cs` (982 lines — the largest first-party file, but cohesive, **not** a
god class). Not a defect; only tackle if you want to reduce the file.

**Refactor:** the live-reload / `FileSystemWatcher` concern (`StartWatching`/`StopWatching`/
`OnSkinsFolderChanged`/`ReloadFromDisk`/debounce, ~:278–336, plus `SetLiveReloadEnabled`) is separable from
the apply logic. Extract a `SkinFolderWatcher` that raises a "reload requested" callback; `SkinService`
keeps the apply pipeline. Only worth doing next time you're in this file. Behaviour-preserving → covered by
existing skin tests; no red-first needed (it's a refactor, not a bug fix).

---

## Suggested sequencing / commits

1. **Item 1** (data loss) — own commit, red-first.
2. **Item 3** (scheduler I/O) — own commit, red-first.
3. **Item 4** (carried identity) — own commit, red-first; needs the short investigation step first.
4. **Item 2** (fire-and-forget helper) — own commit; helper + conversions.
5. **Item 5** (drag helper) — own commit, pure extraction.
6. **Item 6** — optional, only if time.

After each: run that project's tests (`dotnet test` for the relevant `*.Tests` project). Do a full build
at the end to confirm all seven analyzers still pass (they enforce the architecture — a green build is part
of "done"). Commit/push only when asked; branch off `main` first (don't commit on `main`).

**Cross-references:** `codebase-analysis-docs/CODE_REVIEW.md` (F2, F7 detail), `docs/message-bus.md`,
`docs/ui-threading.md`, memory `prefers-carried-identity-over-reconstruction`.
