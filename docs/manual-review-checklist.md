# Manual review checklist

A risk-targeted list of areas to review by hand, because "it works in the UI" only proves the
*read path for the states you visited* — the dangerous defects live in the write path, the
cross-assembly path, the failure path, and the over-time path, none of which a working screen shows.

Ranked **silent + irreversible first, cosmetic last.** Tick areas off as we walk them together;
update file:line as the code moves. Generated 2026-06-22 from a grep pass over the real codebase.

How to use: pick one area, pull the relevant code **plus its test's assertions** into a session, and
judge "does the test check the state that actually matters?" If it smells, dig.

---

## 1. Persistence — commit-once on the right scope  *(silent data loss)*

- [ ] Convention: repos **stage only**; the scope owner commits once via `IUnitOfWork<TContext>`.
      Verify each write path commits exactly once, at the right scope.
- [ ] `Plugins/Album.Plugin/MediaScan/TrackScanService.cs` — `SaveChangesAsync` at :171 (inside a loop?)
- [ ] `Plugins/Album.Plugin/MediaScan/TrackIdentificationService.cs` — three commit sites in one area
      (:114, :124, :203); confirm intended, not accidental partial commits.
- [ ] `Aurena.Playlists/Services/PlaylistMediaLibrary.cs` — four `SaveChangesAsync` (:109, :231, :257, :342, :360).
- [ ] Direct `context.SaveChanges` that bypass `IUnitOfWork` — intentional or a convention leak?
      `Aurena.Infrastructure/Services/RatingService.cs`,
      `Aurena.Infrastructure/Data/TrackIndex/PlaybackHistoryRecorder.cs`,
      `Aurena.Infrastructure/Data/TrackIndex/TrackIndexService.cs` (+ explicit `transaction.CommitAsync` in `RemoveAsync`).

**Smell:** UI shows the saved value from the in-memory VM/change-tracker while the DB row is wrong or
unsaved. Only visible on reload or when another plugin reads the row.

## 2. Event-subscription lifetime  *(leak / double-fire over time)*

Roughly 134 `+=`/`Subscribe<>` against ~42 `-=`/dispose. `Subscribe<>` returns an `IDisposable` that
many call sites discard.

- [ ] **Good pattern to match:** `Aurena.UI/Common/VuMeter/VuMeterViewModel.cs` captures into
      `_busSubscriptions.Add(messageBus.Subscribe<…>(…))`.
- [ ] `Aurena.UI/Common/PlayerTransport/PlayerTransportViewModel.cs` — 9 subscriptions
- [ ] `Plugins/Album.Plugin/Albums/AlbumsPluginViewModel.cs` — 7 subscriptions, return value not captured
- [ ] `Aurena.Playlists/Editor/PlaylistsEditorViewModel.cs` / `Aurena.Playlists/MainView/PlaylistsViewModel.cs` — 4 each
- [ ] `Plugins/Album.Plugin/Tracks/TrackListViewModel.cs` — 6 subscriptions

**Smell:** the subscribing VM is **transient / re-created per navigation** (then old instances linger and
their handlers double-fire after open→close→reopen). If it's a singleton, it's fine — that's the question
to answer for each.

## 3. Swallowed exceptions  *(happy path looks fine, failure path lies)*

High `catch (Exception)` count. Each should log-and-rethrow or have a deliberate continue reason.

- [ ] `Aurena.UI/MediaScanCoordinator.cs` — 8 catches (:117, :130, :144, :201, :246, :268)
- [ ] `Plugins/Album.Plugin/MediaScan/TrackScanService.cs` — 6 catches
- [ ] `Plugins/Album.Plugin/MediaScan/AlbumTagWriter.cs` / `TrackIdentificationService.cs`

**Smell:** a bare swallow on a **write path** — "it saved" silently becomes "it didn't."

## 4. Integration-event immutability  *(cross-plugin corruption)*

~50 integration events under `Aurena.Core/Events/Integration/`.

- [ ] Spot-check payloads carry IDs / value-type DTOs / enums / primitives; collections are
      `ImmutableArray<T>` of immutable elements.
- [ ] The **one** sanctioned exception is `MediaEngineTrackChangedEvent` (carries live `TrackCollection`,
      treated read-only). Any *other* event carrying a mutable aggregate or live EF entity is a bug.

## 5. God-classes — correctness-by-overload  *(low urgency, high latent risk)*

Not bugs themselves, but where bugs hide. Review only when you touch them.

- [ ] `Plugins/Album.Plugin/Albums/AlbumMediaLibrary.cs` (489 lines, implements **three** interfaces:
      `IHostedService, ISearchIndexRebuilder, IMediaScanConsumer`) — refactoring backlog #1.
- [ ] `Plugins/Album.Plugin/MediaScan/TrackScanService.cs` (503 lines)
- [ ] `Aurena.Playlists/Services/PlaylistMediaLibrary.cs` (436 lines)

---

## Principle

UI correctness proves the read path for states you visited. When a change touches **persistence, events,
disposal, or error handling**, "it works in the app" is not evidence — glance at the test's *assertions*
to see what state it actually checked. When a change is presentation logic, manual use is sufficient and
reading the test is wasted time. The skill is telling those two apart.
