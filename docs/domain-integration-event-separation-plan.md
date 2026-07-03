# Plan: separate domain events from integration events

Status: **NOT STARTED** — planning complete, ready to execute cold.

## Goal

Make the domain-event / integration-event distinction explicit and enforceable, so that:

1. **Event visibility means one thing again.** Today `public` on an `AppEvent` conflates three
   unrelated reasons — consumed by another module, consumed by the host, or serialised for the
   remote API. The remote-serialisation reason is dragging module-private events into `public`,
   defeating the `internal`-by-default rule in CLAUDE.md.
2. **The genuine cross-module contracts are named and policed.** A small set of events actually
   crosses module boundaries; everything else is a module-private domain event.

## Non-goals (explicitly out of scope)

- **No Outbox/Inbox.** Aurena deliberately uses reconcile-over-outbox (idempotent push + scan
  reconcile + durable retry queue). This plan does *not* add durable messaging. It only makes the
  integration set explicit so an outbox *could* be added later cheaply if ever wanted.
- **No domain→integration *translation step*.** This plan does not introduce paired events (a rich
  in-module domain event translated into a separate conformed integration twin at the boundary). Most
  cross-module events are already conformed; the few that aren't are made immutable *in place* (Phase 1
  step 5), not split into a twin. (Some integration payloads *do* get reshaped for immutability — that
  is in scope; what's out of scope is the publish-a-second-event translation pattern.)

## Background findings (verified 2026-06-16)

- **Every `Playlist*` event is published *and* consumed entirely inside `Aurena.Playlists`.**
  Nothing outside the module subscribes to them (`AddPlaylistEvent`, `SavePlaylistEvent`,
  `RemovePlaylistEvent`, `PlaylistChangedExternallyEvent`, `PlaylistAddedEvent`,
  `PlaylistUpdatedEvent`, `PlaylistsAddedEvent`, `PlaylistRemovedEvent`). They are de-facto
  **domain events** and should be `internal`.
- **They are `public` + `[MessagePackObject]` only by vestigial convention.** The remote layer
  (`Aurena.Remote/Sse/SseEventRelay.cs`) fans events out as **JSON DTOs** (`SseJsonContext`,
  `TrackCollectionDto`, etc.) and **does not subscribe to any Playlist event**.
- **MessagePack is entirely unused at runtime (verified — see Phase 4).** Not just for events:
  `MessagePackSerializer`/`IMessageSerializer<byte[]>` is registered but **injected by nothing**;
  there are **no** `Serialize/Deserialize` call sites; the message bus dispatches in-process object
  references (no serialise/clone); there is **no** SignalR MessagePack protocol. The only consumer
  is one test that news up the serializer to test it in isolation (its "backs the event bus" comment
  is stale). So every `[MessagePackObject]` is dead weight and MessagePack can be removed wholesale.
- **The genuine cross-module event set is tiny.** `TracksRemovedEvent` (Core; published by
  Album.Plugin, consumed by Album.Plugin + Aurena.Playlists), the `MediaLibrary*` coordination
  events (host ↔ media libraries), and `TrackRatingChangedEvent` (Core; cross-cutting). All
  already live in Core and carry IDs/primitives only.
- 60 types carry `[MessagePackObject]` (events and non-events alike); all are vestigial.

## The integration-event seed set (cross-module — must stay accessible + conformed)

Confirm/extend in Phase 0, but the starting list is:

- `TracksRemovedEvent(TrackId[])` — Core
- `TrackRatingChangedEvent(string SourceId, TrackId, int Rating)` — Core
- `MediaLibraryRequestItemsEvent`, `MediaLibrarySearchItemsEvent`, `MediaLibraryScanItemsEvent`,
  `MediaLibraryScanCompletedEvent`, `CancelLibraryScanEvent` — Core (host ↔ media-library contract)
- `TrackFacets` push via `ITrackIndex` — already the canonical integration seam (no change; it is
  the reference example, not an event)

Everything not on this list and not consumed by the host is a **domain event** → module-internal.

---

## Phase 0 — Classification audit (no code change)

Produce the authoritative domain-vs-integration list so later phases are mechanical.

For each `AppEvent` record, determine **publisher project** and **every subscriber project**:

```bash
# All events:
grep -rhn "record .*: AppEvent" --include="*.cs" . | grep -v bin | grep -v obj | grep -v Tests

# For a given event, who subscribes and from where:
grep -rn "Subscribe.*<EventName>" --include="*.cs" . | grep -v bin | grep -v obj
# Who publishes:
grep -rn "new <EventName>(" --include="*.cs" . | grep -v bin | grep -v obj
```

Classify:
- **Integration event** = at least one subscriber lives in a *different* assembly than the
  publisher (or the host coordinates it). Stays in `Aurena.Core`, stays accessible, payload must
  be IDs/primitives/conformed DTO only.
- **Domain event** = publisher and all subscribers in the same module. Moves to that module (if
  not already there), becomes `internal`, MessagePack attribute stripped.

Output: a short table appended to this file (event | publisher | subscribers | verdict). This is
the checklist Phases 1–2 execute against.

**Wire-path gate — SATISFIED (2026-06-16).** The "MessagePack is vestigial" finding was confirmed
beyond events: no `Serialize/Deserialize` call sites anywhere, the serializer is injected by
nothing, the message bus doesn't serialise/clone, and there is no SignalR MessagePack protocol
(no `AddMessagePackProtocol`/`AddSignalR`). The only toucher is `MessagePackSerializerTests`. So
there is **no wire path to break** and stripping is safe. (Re-confirm with the grep below only if
the codebase has moved on since this date.)

```bash
grep -rn "MessagePackSerializer\|IMessageSerializer\|MessagePack\.MessagePackSerializer\|AddMessagePackProtocol" \
  --include="*.cs" Plugins Aurena.Remote Aurena.Web | grep -v bin | grep -v obj
```

**Deliverable:** the classified table. No build impact.

---

## Phase 0 — RESULTS (audit completed 2026-06-16)

Wire-path gate re-confirmed: the only `MessagePackSerializer`/`IMessageSerializer` touchers are
`Aurena.Core/Serializers/*`, its DI registration, and `MessagePackSerializerTests`. No live caller.

**Assembly labels:** Host=`Aurena`, Audio=`Aurena.Audio`, UI=`Aurena.UI`, Remote=`Aurena.Remote`,
Infra=`Aurena.Infrastructure` (these five = the **shell**); modules = `Aurena.Playlists`, `Album`,
`Podcast`, `Retro`, `Jukebox`, `AudioTransformation`. Rule applied: **integration** = a subscriber in a
different assembly than the publisher, OR the host coordinates it (incl. the Infra settings-persistence
subscriber), OR ≥2 modules share the contract. **domain** = publisher + all subscribers in one assembly.

Test-fixture events excluded (`FastEvent`/`SlowEvent`/`OrderedEvent`/`TestSettingsEvent` in
`Aurena.Tests`). **86 production events** classified.

### ⚠ Key finding — the settings-persistence subscriber drags ~16 settings events to integration

`Aurena.Infrastructure/Services/SettingsPersistenceService` calls `_messageBus.SubscribeAsync(handler)`
for **every** event registered via `Register<T>` / `AddSettingsPersistence<T>`. That Infra subscriber
is cross-assembly, so by the rule **every persisted settings event is an integration event** — even
ones whose own pub+sub sit inside one module (`RetroSettingsChangedEvent`, `JukeboxSettingsChangedEvent`,
`AlbumSortChangedEvent`, `VuMeterSettingsChangedEvent`, `MediaScanSettingsChangedEvent`,
`CdRipperSettingsChangedEvent`, `PodcastSettingsChangedEvent`). This corrects the earlier memo which
listed several of these as domain. **DECISION (2026-06-16): integration (strict)** — accepted as
integration; they stay `public` in `Aurena.Core/Events/Integration/`. The Infra persistence subscriber
makes them a genuine host contract today; no mechanism change. (Making them domain would require
reworking `AddSettingsPersistence<T>` so a module persists its own settings without a public
cross-assembly event — deliberately out of scope.)

### Domain events (publisher + all subscribers in one assembly) → `internal`, module `Events/` folder

| Event | Assembly | Current location | Action |
|-------|----------|------------------|--------|
| `AddPlaylistEvent`, `SavePlaylistEvent`, `RemovePlaylistEvent`, `PlaylistChangedExternallyEvent`, `PlaylistAddedEvent`, `PlaylistUpdatedEvent`, `PlaylistsAddedEvent`, `PlaylistRemovedEvent` | Playlists | `Aurena.Playlists/Events/` | internalise (Phase 2) |
| `AlbumAddedEvent`, `AlbumUpdatedEvent`, `AlbumRemovedEvent`, `AlbumsAddedEvent`, `AlbumDeleteFailedEvent`, `MediaEngineFileScannedEvent`, `DeleteAlbumRequestEvent`, `AlbumMergeCompletedEvent`, `SaveTrackTagsRequestedEvent` | Album | `Album.Plugin/Events/` (+ `Tools/MergeAlbum/`) | internalise; pull stray into `Events/` |
| `AlbumSearchResultsEvent`, `TrackSearchResultsEvent` | Album | `Album.Plugin/Search/` (stray) | internalise; move to `Events/` |
| `AlbumArtworkRequestEvent`, `RescanAlbumRequestEvent` | Album | **`Aurena.Core/Events/`** | **move Core→Album** + internalise |
| `PodcastLibraryUpdatedEvent`, `PodcastRefreshStartedEvent`, `PodcastRefreshProgressEvent`, `PodcastRefreshCompletedEvent`, `RefreshPodcastsRequestedEvent` | Podcast | `Podcast.Plugin/Events/` | internalise |
| `RetroLibraryLoadedEvent`, `RetroLibraryScanCompletedEvent`, `RetroScanStartedEvent`, `RetroFileScannedEvent`, `RetroCollectionFoundEvent` | Retro | `Retro.Plugin/Library/`, `/Scan/` (stray) | internalise; move to `Events/` |
| `EncodingProfilesChangedEvent` | AudioTransformation | `AudioTransformation.Plugin/Encoding/` (stray) | internalise; move to `Events/` (NOT persisted) |
| `PlaybackEndedEvent`, `TransitionCompletedEvent` | Audio | **`Aurena.Core/Events/`** | **move Core→Aurena.Audio** + internalise |

### Integration events → `public`, `Aurena.Core/Events/Integration/`

| Event | Pub → Sub (assemblies) | Current loc | Notes |
|-------|------------------------|-------------|-------|
| `TracksRemovedEvent` | Album → Album+Playlists | Core | **reshape** `TrackId[]`→`ImmutableArray<TrackId>` |
| `TrackRatingChangedEvent` | Infra → Album+Retro | Core | already conformed |
| `AlbumRipCompletedEvent` | AudioTransformation → Album | Core | already conformed |
| `MediaPoolsChangedEvent` | Infra → Podcast+AudioTransformation | Core | conformed |
| `PlayingCollectionGenresChangedEvent` | Album → Audio | Core | conformed |
| `JukeboxSkipNextRequestedEvent` | UI → Jukebox | Core | conformed |
| `TrackChangedEvent` | Audio → Playlists+UI+Retro+Album | Core | conformed (int index) |
| `AppModeChangedEvent` | Host → Remote+UI+Jukebox | Core | conformed |
| `MediaEngineTrackChangedEvent` | many → Audio+Remote+Jukebox+Infra | Core | **reshape**: carries mutable `TrackCollection` → DTO |
| `JukeboxQueueChangedEvent` | Jukebox → Remote+UI+Jukebox | Core | **reshape**: verify `JukeboxState` immutable / snapshot |
| `LibraryIndexingProgressEvent` | Album → Host | Core | conformed |
| `MediaLibraryRequestItemsEvent` | Album+Playlists (shared) | Core | protocol |
| `MediaLibraryScanItemsEvent` | Album+Retro (shared) | Core | protocol |
| `CancelLibraryScanEvent` | Album+Retro (shared) | Core | protocol |
| `MediaLibraryScanCompletedEvent` | Album-only today | Core | ⚑ protocol family; single-module now (could be domain) |
| `MediaLibrarySearchItemsEvent` | Album-only today | **Album** | ⚑ protocol family; if integration, move Album→Core |
| `MediaBrowserViewChangedEvent` | modules → Host | Core | host nav |
| `MediaBrowserTrackCollectionChangedEvent` | Host+Remote → Remote+Retro+Album | Core | host nav |
| `OpenCollectionEvent` | modules → Host | Core | host nav |
| `NavigateToPlayingCollectionEvent` | UI → Host | Core | host nav |
| `RequestPluginTabChangeEvent` | AudioTransformation+Podcast → Host | Core | host nav |
| `MediaPlayerStateChangedEvent` | Audio → Remote+UI | Core | telemetry |
| `MediaEngineTrackPositionChangedEvent` | Audio → Remote+UI+Podcast | Core | telemetry |
| `SpectrumLevelChangedEvent` | Audio → UI | Core | telemetry |
| `VolumeChangedEvent` | Remote+UI → Remote+UI | Core | telemetry |
| `TransitionStartedEvent` | Audio → Audio+UI | Core | (memo missed this — it IS integration) |
| `CrossfadeSettingsChangedEvent` | UI → Audio+UI (+Infra persist) | Core | audio config |
| `EqualizerBandChangedEvent` | UI → Audio | Core | audio config |
| `EqualizerGainsChangedEvent` | Audio+UI → Audio+UI | Core | audio config |
| `EqualizerSettingsChangedEvent` | UI → Audio (+Infra persist) | Core | audio config |
| `AudioOutputDeviceChangedEvent` | Host → Audio | Core | audio config |
| `SubsonicServerStateChangedEvent` / `SubsonicServerStateRequestedEvent` | Host↔UI | Core | request/state |
| `RemoteApiStateChangedEvent` / `RemoteApiStateRequestedEvent` | Remote↔UI | Core | request/state |
| `RemoteAccentChangedEvent` | Host → Remote | Core | conformed |
| `ThemeSettingsChangedEvent` | UI → Host+Infra | Core | settings (persist) |
| `SubsonicServerSettingsChangedEvent` | UI → Host+Infra | Core | settings (persist) |
| `AudioMuseSettingsChangedEvent` | UI → Playlists+Infra | Core | settings (persist) |
| `RemoteApiSettingsChangedEvent` | UI → Remote+Infra | Core | settings (persist) |
| `SmtpSettingsChangedEvent` | UI → Infra | Core | settings (persist) |
| `SelectedPluginChangedEvent` | Host → Infra | Core | settings (persist) |
| `EditorPanelExpandedChangedEvent` | Host → Infra | Core | settings (persist) |
| `VuMeterSettingsChangedEvent` | UI → UI+Infra | Core | ⚑ settings-persist only (was "domain" in memo) |
| `AlbumSortChangedEvent` | Album → Album+Infra | Album | ⚑ settings-persist only; if integration, move Album→Core |
| `MediaScanSettingsChangedEvent` | Album → Infra | Album | ⚑ settings-persist only; move Album→Core |
| `CdRipperSettingsChangedEvent` | AudioTransformation → Infra | AudioTransformation | ⚑ settings-persist only; move →Core |
| `PodcastSettingsChangedEvent` | Podcast → Infra | Podcast | ⚑ settings-persist only; move →Core |
| `RetroSettingsChangedEvent` | Retro → Retro+Infra | Retro | ⚑ settings-persist only; if integration, move →Core |
| `JukeboxSettingsChangedEvent` | Jukebox → Jukebox+Infra | Jukebox | ⚑ settings-persist only; if integration, move →Core |

### Dead events (no publisher AND/OR no subscriber) → delete

| Event | Location | Finding |
|-------|----------|---------|
| `MediaBrowserAlbumUpdatedEvent` | `Album.Plugin/Events/` | already `internal`; zero pub + zero sub — dead |
| `RetroCollectionSelectedEvent` | `Retro.Plugin/Library/RetroLibraryEvents.cs` | already `internal`; zero pub + zero sub — dead |

---

## Phase 1 — RESULTS (completed 2026-06-16)

Done, build clean + 728 tests green: markers `IDomainEvent`/`IIntegrationEvent` added in
`Aurena.Core/Events/`; all events marked (41 domain / 43 integration); completeness check
`EventClassificationAssert` in `Aurena.Testing` wired into Aurena.Tests (Core+shell+Playlists) and each
plugin test project; 43 Core integration events moved to `Aurena.Core/Events/Integration/` (namespace
kept `Aurena.Core.Events`); `RequestPluginTabChangeEvent` promoted to an `AppEvent`; 2 dead events
deleted; CLAUDE.md "Events" section added.

**Phase 0 verdict corrected here:** the 7 "module integration" settings/search events
(`MediaLibrarySearchItems`, `AlbumSortChanged`, `MediaScanSettings`, `CdRipperSettings`,
`PodcastSettings`, `RetroSettings`, `JukeboxSettings`) are **domain, not integration** — their only
cross-assembly "consumer" is the settings-persistence service via a *generic* `AddSettingsPersistence<T>`
call **named by the plugin itself**, which does not require the type to be `public`. (`CdRipperSettings`
even carries the plugin-only enum `ParanoiaMode`, so it cannot live in Core.) They stay `internal` in
their plugins. Only events the host names *concretely* (`SettingsPersistenceService.Register<T>`) are
integration. Rule refined accordingly in CLAUDE.md.

**Payload reshaping:** `TracksRemovedEvent` → `ImmutableArray<TrackId>` ✓; `JukeboxState.Queue` →
`ImmutableArray<JukeboxEntry>` (entries already immutable) ✓. `MediaEngineTrackChangedEvent` **left
carrying `TrackCollection`** — investigation showed 4 of its 5 consumers need the live aggregate
(`AudioPlayService` plays from it, `AutoEqualizerCoordinator` reads its `IGenredCollection` genres, the
SSE relay calls `RefreshAsync(collection)`, the history recorder reads its tracks). It is a play /
collection-distribution event, not a pure notification; a thin DTO would break playback. Documented as a
deliberate exception (read-only by convention); a true fix needs a command/notification split (deferred).

## Phase 1 — Name and police the integration set

### How to identify which is which

**Diagnostic (for classifying an existing event):** an event is an **integration event** if any
subscriber lives in a *different assembly/module* than the publisher, **or** the same event
contract is published/handled by **two or more modules** (a shared protocol — e.g. the
`MediaLibrary*` events implemented by both Album and Retro). If every publisher and subscriber sits
in one assembly, it is a **domain event**. The bounded contexts are the plugins
(`Album.Plugin`, `Podcast.Plugin`, `RetroFormats.Plugin`, `Jukebox.Plugin`,
`AudioTransformation.Plugin`, `Aurena.Playlists`); `Aurena` / `Aurena.UI` / `Aurena.Audio` /
`Aurena.Remote` / `Aurena.Infrastructure` form the application shell.

```bash
# publisher vs subscriber modules for one event:
grep -rlE "new <Event>\(" --include="*.cs" .       # publishers
grep -rlE "Subscribe(Async)?<<Event>>" --include="*.cs" .   # subscribers
```

**Structural markers (target state, so you don't re-run the diagnostic each time).** Every event is
classified **three** legible ways at once:

| Signal | Domain event | Integration event |
|--------|--------------|-------------------|
| Marker interface | `: AppEvent, IDomainEvent` | `: AppEvent, IIntegrationEvent` |
| Location | the module's own flat `Events/` folder | `Aurena.Core/Events/Integration/` (`Aurena.Core.Contracts` namespace) |
| Visibility | `internal` | `public` |

**Folder layout (asymmetric — decided 2026-06-16).** The Domain/Integration split is reflected in
folders only where it carries information:
- **Integration events → `Aurena.Core/Events/Integration/`.** They *must* live in Core regardless:
  they cross assembly boundaries and plugins can't reference each other, so Core is the only place
  they can sit. Grouping them in an `Integration/` subfolder cordons the genuine cross-module
  contracts from Core's shell-internal events.
- **Domain events → each module's flat `Events/` folder.** No `Domain/`/`Integration/` subfolders in
  a module: after the refactor *everything a module owns is a domain event* (the integration ones
  moved to Core), so a subfolder split there would be empty scaffolding. The flat folder + `internal`
  visibility already say "domain".
- **Pull stray events into `Events/`.** ~8 events are currently co-located with their feature rather
  than in `Events/` — `Album.Plugin/Search/{Album,Track}SearchResultsEvent.cs`,
  `Album.Plugin/Tools/MergeAlbum/AlbumMergeCompletedEvent.cs`,
  `AudioTransformation.Plugin/Encoding/EncodingProfilesChangedEvent.cs`,
  `Podcast.Plugin/Settings/PodcastSettingsChangedEvent.cs`,
  `RetroFormats.Plugin/Library/RetroLibraryEvents.cs`, etc. Move these into their module's `Events/`
  folder as part of the per-module pass so the "domain events live in `Events/`" rule holds uniformly.

All three are *enforceable*: the marker is type-checked by the completeness test in step 2, and the
`internal` visibility makes the compiler block cross-module subscription to a domain event for free.
(No name suffix — an earlier draft added `…DomainEvent`/`…IntegrationEvent` suffixes for call-site
legibility, but they were dropped: a solution-wide rename touching every publish/subscribe site for a
signal that isn't type-checkable on its own. The marker is the contract.)

### Steps

1. Add **two** pure marker interfaces in `Aurena.Core` — `public interface IDomainEvent` and
   `public interface IIntegrationEvent` (no members; see "Common properties?" below for why they stay
   empty). Two markers (rather than integration-only, domain-by-absence) make "unclassified" a
   *distinct, detectable* state, which is what lets the completeness test in step 2 force a conscious
   choice on every event.
2. Add a completeness test so an event cannot be added without being classified (every concrete
   `AppEvent` must implement exactly one marker):
   ```csharp
   [Fact]
   public void Every_AppEvent_is_classified()
   {
       var events = EventAssemblies                       // Core + every plugin/shell assembly
           .SelectMany(a => a.GetTypes())
           .Where(t => typeof(AppEvent).IsAssignableFrom(t) && !t.IsAbstract);
       foreach (var e in events)
       {
           var domain = typeof(IDomainEvent).IsAssignableFrom(e);
           var integration = typeof(IIntegrationEvent).IsAssignableFrom(e);
           Assert.True(domain ^ integration,
               $"{e.Name} must implement exactly one of IDomainEvent / IIntegrationEvent");
       }
   }
   ```
   (This catches "forgot to classify". Verifying the marker matches *actual* cross-assembly
   subscription topology would need Roslyn/source analysis — a deferred nice-to-have; the `internal`
   visibility check already blocks the common "domain event leaked cross-module" case.)
3. Apply markers. This touches each event's declaration plus moving the integration set into Core —
   no call-site rename needed (the type names don't change):
   - Integration set → `: AppEvent, IIntegrationEvent`, moved into `Aurena.Core/Events/Integration/`
     (`Aurena.Core.Contracts` namespace), `public`.
   - Domain set → `: AppEvent, IDomainEvent`, kept `internal` in their module.
   - Sequence it after Phase 0 (the classified table is the worklist) and ideally fold the per-module
     domain markers into the same commits as Phases 2–3 so each module is touched once.
4. Write the rules into CLAUDE.md:
   - *"A module may subscribe to another module's `IIntegrationEvent`s only — never its
     `IDomainEvent`s. Domain events are `internal` to their module; integration events are `public`
     in `Aurena.Core.Contracts`."*
   - **Payload contract (tiered):**
     - **Integration events are deeply immutable.** Carry IDs / value-type DTOs / enums / primitives;
       never a mutable domain aggregate or live EF entity. Collections use `ImmutableArray<T>` (not
       `List<T>` and not bare `IReadOnlyList<T>`, which is only a view), and their **elements must
       be immutable too** — an `ImmutableArray<Playlist>` is not immutable if `Playlist` is.
     - **Domain events may be mutable** (they stay inside one module where both sides are controlled).
       The guard is convention, not structure: *"never mutate an event payload inside a handler."*
       Where a handler must hold state past the async dispatch gap, hand it a snapshot, not the live
       entity.
5. **Reshape the integration payloads that violate the immutability rule** (this is real work, not a
   no-op — the no-op assumption was wrong). Known offenders from the Phase-0 scan:
   - `TracksRemovedEvent(TrackId[])` → `ImmutableArray<TrackId>` (elements already immutable structs —
     the easy worked example).
   - `MediaEngineTrackChangedEvent(TrackCollection, int)` → carries a **mutable `TrackCollection`
     aggregate** across modules; replace with an immutable track-identity DTO (id/name/index), as the
     SSE relay already projects it to `TrackChangedDto` anyway.
   - `JukeboxQueueChangedEvent(JukeboxState)` → verify `JukeboxState` immutability; if mutable, carry
     an immutable snapshot DTO (it already serialises to a DTO at the SSE edge).
   - Events already conformed (no change): `TrackRatingChangedEvent`, `AlbumRipCompletedEvent`,
     `PlayingCollectionGenresChangedEvent`, `MediaPoolsChangedEvent`, `AppModeChangedEvent`,
     `TrackChangedEvent`, the `MediaLibrary*` set, and the shell telemetry events
     (`MediaPlayerStateChangedEvent`, `SpectrumLevelChangedEvent`, …) which carry enums/primitive
     arrays.

### Common properties on the markers? — No (keep them empty)

`AppEvent` is already a bare `public abstract record AppEvent;`, and a scan of every event found **no
shared cross-cutting members** — no timestamp, event id, or correlation id; the only `Guid`/`SourceId`
fields are payload-specific (`TrackRatingChangedEvent.SourceId`, `PlayingCollectionGenresChangedEvent.
CollectionId`). Nothing consumes such metadata today (the bus dispatches in-process, in order). So
both markers stay **member-less**.

The one realistic future trigger for shared metadata is an **outbox**: at-least-once delivery wants
`EventId` (idempotent dedup) and `OccurredUtc` (ordering/diagnostics) — and *only on integration
events*. If that day comes, that is also the moment to promote `IIntegrationEvent` from an interface
to a base record `IntegrationEvent : AppEvent` carrying those fields (an interface can only declare
members each record must re-implement; a base record provides them once). Until then: pure markers,
no members. Don't add speculative metadata now.

**Verify:** `dotnet build` clean; the completeness test green; no behavioural change. Commit:
*"Classify events with IDomainEvent / IIntegrationEvent markers + build-checked completeness test"*.

---

## Phase 2 — Internalise the Playlists module's domain events

This is the highest-value, lowest-risk change and the template for other modules.

1. For each `Aurena.Playlists/Events/*.cs` event (all 8 are module-private per the finding):
   - Remove `[MessagePackObject(true)]` and the `using MessagePack;`.
   - Change `public sealed record` → `internal sealed record`, add `: AppEvent, IDomainEvent`.
2. Build. Fix any now-broken references — expected to be **none outside the module** (verified: no
   external subscribers). The Playlists csproj already has `InternalsVisibleTo` for its test
   project, so `Aurena.Playlists.Tests` keeps compiling.
3. Confirm the SSE/remote path is unaffected (it never referenced these events).
4. Run the Playlists test suite (`Aurena.Playlists.Tests`) + a full build.

**Verify:** `dotnet test` green for `Aurena.Playlists.Tests`; app smoke (open Playlists, add/edit/
remove a playlist, smart-playlist refresh, Subsonic create/update via remote). Commit:
*"Internalise Playlists domain events (IDomainEvent); strip vestigial MessagePack"*.

---

## Phase 3 — (Follow-on, optional) Sweep the other modules

Repeat Phase 2 per module, one commit each, using the Phase-0 table: Album, Podcast, Retro,
Jukebox, AudioTransformation. This dovetails with the existing
`plugin_internalisation_playbook` (UnitOfWork + internal-by-default + strip vestigial MessagePack).
Each module: domain events → `internal`, MessagePack stripped; integration events left in Core.

**Stop after Phase 2 if you only want the Playlists win** — Phase 3 is the same move applied wider.

---

## Phase 4 — Remove MessagePack entirely

MessagePack is dead at runtime (see findings + the satisfied wire-path gate). This phase deletes it
outright. **It is independent of the event-separation work** and can be done first, on its own, or
last — but note the overlap below.

**Ordering note.** Phases 2–3 already strip `[MessagePackObject]` from event types as a side effect.
The tidiest sequence is to do **Phase 4 first**: it strips the attribute from *all* 60 types (events
*and* non-events — e.g. `JukeboxEntry`, sidecar records, DTOs) in one mechanical sweep, after which
Phases 2–3 only need to flip `public` → `internal`. If you instead do 2–3 first, Phase 4 just mops
up the remaining non-event types.

Steps:

1. **Strip the attributes everywhere** (60 files): remove `[MessagePackObject(...)]` (60) and
   `[IgnoreMember]` (4), and the `using MessagePack;` directive (60). No `[Key]`/`[Union]`/
   `[SerializationConstructor]` are in use (the projects rely on `MessagePackAutoKey`), so there is
   nothing else attribute-wise to unwind.
   ```bash
   grep -rln "MessagePackObject\|IgnoreMember\|using MessagePack" --include="*.cs" . | grep -v bin | grep -v obj
   ```
2. **Delete the serializer + its abstraction + test:**
   - `Aurena.Core/Serializers/MessagePackSerializer.cs`
   - `Aurena.Core/Serializers/IMessageSerializer.cs` (generic, but `MessagePackSerializer` is its
     only implementor and nothing injects it — confirm with the grep below, then delete)
   - `Aurena.Tests/Core/MessagePackSerializerTests.cs`
   ```bash
   grep -rn ": IMessageSerializer\|IMessageSerializer<\|GetRequiredService<IMessageSerializer" \
     --include="*.cs" . | grep -v bin | grep -v obj | grep -v "interface IMessageSerializer"
   ```
3. **Remove the DI registration:** the `.AddSingleton<IMessageSerializer<byte[]>, MessagePackSerializer>()`
   line in `Aurena.Infrastructure/ServiceCollectionExtensions.cs`.
4. **Remove the package references + MSBuild settings:**
   - `Aurena.Core/Aurena.Core.csproj`: the `MessagePack`, `MessagePack.Annotations`,
     `MessagePackAnalyzer` `<PackageReference>`s **and** the `<EnableMessagePackAnalyzer>`,
     `<MessagePackAutoKey>`, `<MessagePackGeneratorAccessModifier>` properties.
   - `Aurena.Infrastructure/Aurena.Infrastructure.csproj`: the `MessagePack` `<PackageReference>`.
   - `Directory.Packages.props`: the central MessagePack version entries.
   - These are the only two csprojs that reference MessagePack directly; plugin projects pick up the
     annotations transitively via `Aurena.Core`, so removing them here clears the whole graph. The
     build will surface anything missed.

**Verify:** full `dotnet build` + `dotnet test` green across the solution; confirm no
`GeneratedMessagePackResolver` is emitted any more and no analyzer/CPM errors. Commit (or a couple of
commits — attribute sweep, then infra removal): *"Remove unused MessagePack serialization"*.

**Net:** drops a build-time source generator + analyzer + two package refs and ~64 dead attributes,
for a smaller, faster-building codebase with no runtime change — exactly the kind of subtractive
change CLAUDE.md favours.

---

## Considered & deferred — splitting the bus by event kind

**Decision: do NOT split the bus.** Keep one `IMemoryMessageBus`; the markers are classification +
enforcement metadata only, not a routing key.

The idea was a routing facade — `if (e is IIntegrationEvent) _messageBus.Publish(e); else
_domainDispatcher.Dispatch(e);` — with a throw for anything unclassified. Rejected because, today, the
two kinds have **identical delivery semantics** (in-process, in-memory, non-blocking dispatch,
per-subscriber serial FIFO, weak-ref), so a second dispatcher is the same mechanism twice. It would also:

- Add a silent failure mode — subscribers must pick the right bus; subscribing on the wrong one means
  the event is never received, with no compile error. That cuts against the "obvious at a glance" goal.
- Put routing at the call site (the sketch's shape), pushing policy onto every publisher.
- The `throw "unrecognised"` branch is **dead code**: the Phase-1 completeness test already guarantees
  every `AppEvent` implements exactly one marker, and `Publish<T> where T : AppEvent` blocks non-events.

**Why deferring costs nothing:** because every event is marked, the split can be introduced *later,
inside the single `Publish`, without touching any call site* — branch on `e is IIntegrationEvent` there.
The marker is the latent seam.

**Re-open this only on a semantic trigger, not a cosmetic one:**
- **An outbox** for at-least-once integration delivery (the deferred reliability lever), or
- **Transactional domain dispatch** — domain events handled synchronously inside the unit-of-work
  commit (true DDD domain events), while integration events stay async/post-commit.

Either is a change to the consistency model (Aurena's consistency currently comes from the serial-bus
FIFO ordering + reconcile, not in-transaction dispatch), and *that* is when a distinct domain dispatcher
earns its place. Until then: one bus.

---

## Risks / gotchas

- **MessagePack is being removed wholesale (Phase 4), not preserved.** Stripping `[MessagePackObject]`
  from any type is safe because nothing serialises it at runtime. There is no event that must *stay*
  MessagePack-serialised, so no `StandardResolverAllowPrivate` concern. If Phase 4 is deferred, the
  attribute on event types is still harmless to strip in Phases 2–3.
- **Don't internalise an integration event.** `TracksRemovedEvent`, the `MediaLibrary*` set and
  `TrackRatingChangedEvent` must remain accessible in Core. Phase 0 is what prevents a mistake here.
- **`InternalsVisibleTo` already covers tests** — never widen visibility for a test (CLAUDE.md).
- **No EF compiled-model impact** — this touches events only, not entities/contexts.
- **Remote/web unaffected** — SSE uses its own JSON DTOs; double-check no new event needs relaying.

## Rollback

Each phase is an independent commit; revert the commit. Phase 2 is a pure visibility/attribute
change with no behavioural surface, so revert is clean.

## Definition of done

- An `IIntegrationEvent` marker (or `Core.Contracts`) names every cross-module event; the
  subscription rule is in CLAUDE.md.
- Playlists' 8 events are `internal`, MessagePack-free, tests green, app smoke clean.
- `public` on a remaining event now means exactly one thing: it is an integration contract (or a
  host-consumed coordination event). No event is `public` solely to be serialised.
- (Phase 4) No `[MessagePackObject]`/`MessagePack` package reference/serializer remains in the
  solution; build + full test suite green; no `GeneratedMessagePackResolver` emitted.
