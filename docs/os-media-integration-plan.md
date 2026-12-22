# OS Media Integration — Implementation Plan

> Self-contained plan. **Phase 1 is built** (2026-09-27, branch `feature/os-media-integration`); phases 2–4
> are not. Written to survive a context reset — every anchor, decision and trap needed to execute is in this
> document. Investigated 2026-09-27 against `main`.

## Context & goal

Aurena currently tells the operating system nothing about what it is playing. A grep of the tree finds
no MPRIS, no SMTC, no `MediaPlayer.framework`, and no media-key or global-hotkey handling of any kind:
press F8 during playback on macOS and Music.app opens.

Every desktop OS has a first-class place for now-playing state, and each one *also* routes the media
keys to whoever owns that surface. So this is **one feature with three back-ends**, not three
features, and media keys need no hotkey registration — a keyboard hook would be the wrong door
(on macOS it needs Accessibility permission and still loses to Music.app).

What the user gets, per platform:

| Platform | Surface | Also comes free |
| --- | --- | --- |
| macOS | Control Centre tile, lock screen, menu-bar Now Playing widget | F7/F8/F9, AirPods pinch, Now Playing remote on iPhone/Watch, "Hey Siri, pause" |
| Windows | The Win11 media overlay above the volume flyout, lock screen | Media keys, headset buttons, Game Bar widget |
| Linux | GNOME lock-screen/panel media widget, Plasma media controller | Media keys, `playerctl`, KDE Connect phone control (a free second remote on the Pi 5 kiosk) |

The work is mostly *not* building a now-playing projection — it is building a second consumer of the
one already running for the web remote.

### Decisions already taken (with Damien)

- **macOS uses an Objective-C shim dylib** (~150 lines) in `Contents/MacOS`, called through one flat
  P/Invoke surface — **not** hand-rolled `objc_msgSend` interop. Rationale: receiving a single button
  press through the ObjC runtime otherwise needs either a runtime-defined class
  (`objc_allocateClassPair` + `class_addMethod` + an `[UnmanagedCallersOnly]` function pointer) or a
  block literal, and one variadic `DllImport` of `objc_msgSend` silently misplaces arguments on arm64.
  Cost accepted: Xcode command line tools become a build dependency on Damien's Mac **and** the
  self-hosted CI agent.
- **Three settings toggles, not one master switch:** *show what's playing in the system's Now Playing*
  / *respond to media keys* / *keep the computer awake while playing*. They are genuinely separate
  wants (someone may want the tile without Aurena taking F8 off another player) and they map 1:1 onto
  the tear-down units, so UI and back-end agree for free.
- **A new `SettingsSectionCategory.OsIntegration`**, owned by `GeneralEditorViewModel`, shown as
  **"OS Integration"**. None of the six existing values fit: `Connectivity` means remote access and
  servers, `Notifications` means outbound email. (First drafted as `Desktop`; renamed by Damien
  2026-09-27 — the settings type was already `OsIntegrationSettings`, so `Desktop` was the odd one out.)
- **Default OFF**, on every toggle, until the shim has run on Damien's second Mac. Same second-Mac gate
  the bundle-seal fix is already waiting behind. Flip the defaults to on in a follow-up once verified.
- **Build order:** seam first (pure C#), then macOS, then Linux, then Windows last — Windows is the
  only phase that changes how the solution builds.
- **Labels name the feature, never the API.** No "MPRIS", "SMTC" or "D-Bus" in any user-facing string.

## Current state (anchors — verify before editing)

**The four events that already carry everything** (all `Aurena.Core/Events/Integration/`, all
`IIntegrationEvent`, all immutable):

- `MediaPlayerStateChangedEvent(PlayerState State)` — `PlayerState` is `NoMedia | Playing | Paused`
  (`Aurena.Core/PlayerState.cs`).
- `TrackChangedEvent(int TrackIndex, TrackCollectionSnapshot? Collection = null)` — fires on fresh
  load, manual skip **and** natural advance; carries the authoritative collection the index points
  into. `Collection` is null only for the stopped signal (`TrackIndex = -1`). **This is the one to
  drive metadata from** — not the heavier `MediaEngineTrackChangedEvent`, which does not fire on a
  natural advance.
- `MediaEngineTrackPositionChangedEvent(TrackId TrackId, float Position, TimeSpan Duration)` —
  `Position` is a **percentage (0–100)** of real duration.
- `VolumeChangedEvent(float Volume, bool IsMuted, AudioVolumeSource Source = AudioVolumeSource.App)`.

**Who publishes them, and how** — `Aurena.Audio/Engines/RoutingMediaPlayerEngine.cs`:

- `OnEngineStateChanged` (~line 666) uses **`PublishSync`**, which runs *sync* handlers **inline on the
  engine's own thread**. See the hazard in Risks.
- `OnEnginePositionChanged` (~line 680) uses ordinary `Publish`.
- Position reports are throttled to **250 ms** by `PositionReportThrottleMs` in
  `Aurena.Core/PcmProviderEngineBase.cs:17` — 4 Hz, not per frame.

**The precedent projection to copy:** `Plugins/Core/RemoteWeb.Plugin/Sse/SseEventRelay.cs` — a
`BackgroundService` that `SubscribeAsync`es to exactly these events and projects them into
`PlaybackStateDto` (`…/Dtos/PlaybackStateDto.cs`) for the web remote. An OS bridge is the same
projection aimed at the local desktop.

**The precedent for commands coming back in:** `Plugins/Core/RemoteWeb.Plugin/RemoteWebHandlers.cs`
lines ~53–77 call `audioService.Play()`, `.Pause()`, `.SkipNextTrack()`, `.SkipPreviousTrack()` and set
`.Position` straight from an HTTP thread; lines ~160–170 set `.Volume` / `.IsMuted` **and then publish
`VolumeChangedEvent`** so the rest of the app sees it. An OS transport button is the same kind of
external entry point — follow this, do not invent new command events.

**Platform-selected service pattern to copy** (three existing instances):

- `Aurena.Audio/AudioServiceCollectionExtensions.cs` lines ~76–95 — `IOutputDeviceRate` with
  Mac/Windows/Linux/Null on `OperatingSystem.IsMacOS()` etc.; `IOutputDeviceVolume` just below it
  (registered separately on purpose — "they are different questions, and a platform can gain one
  without the other").
- `Aurena.Infrastructure/Data/AurenaDataServiceCollectionExtensions.cs` lines ~78–90 —
  `IShareMounter`.

**Interop precedent:** `Aurena.Audio/MacCoreAudio.cs` — the house style for a single declared native
surface (one file, P/Invokes declared once, "only the plumbing lives here"). `Aurena.Audio/Native/Wasapi.cs`
is the Windows equivalent.

**Settings plumbing** (the pattern, as used by MediaScan / Backup / Onboarding in
`Aurena.App/ServiceCollectionExtensions.cs` lines ~96–130):

1. `services.AddPluginSettings<TSettings>(TSettings.SectionName)` — the live singleton.
2. `services.AddSettingsPersistence<TChangedEvent>(TSettings.SectionName, (e, s) => { s["Key"] = e.Value; })`
   (`Aurena.Infrastructure/Services/SettingsRegistrationExtensions.cs:61`).
3. `services.AddSingleton<XSettingsCoordinator>()`, eagerly activated at startup, which subscribes to
   the changed event and keeps the live singleton current.
4. `services.AddSingleton<ISettingsSection>(sp => sp.GetRequiredService<XSettingsViewModel>())`.
5. Register the view template in `Aurena.UI/Editors/Settings/HostSettingsSectionTemplates.cs`
   (`RegisterTemplate(typeof(XSettingsViewModel), typeof(XSettingsView))`) — host-owned sections go
   here because the VMs are `internal` to `Aurena.UI`.

**Settings categories:** `Aurena.UI/Editors/Settings/ISettingsSection.cs` holds both
`SettingsSectionCategory` (declared order **is** on-screen group order) and `ISettingsSection`
(`Category`, `OrderInCategory`, `Initialise()`). Current ownership:

| Editor | Owns |
| --- | --- |
| `LibraryEditorViewModel` | `Library` |
| `ConnectivityEditorViewModel` | `Connectivity` |
| `AiEditorViewModel` | `Ai`, `Assistant` |
| `GeneralEditorViewModel` | `Automation`, `Notifications` |

**Artwork:** `TrackCollectionSnapshot.ArtworkPath` (via `IArtworkCollection` in
`Aurena.Core/Abstractions/ICollectionCapabilities.cs`) gives a **file path**. All three OS APIs accept
a file. Retro collections have no artwork yet.

**UI-thread marshalling:** `Aurena.UI/ViewModelBase.cs` (`OnUi`/`RunOnUi`/`SubscribeOnUi`) and the
injected `IDispatcher` seam + `Aurena.UI/Threading/DispatcherExtensions.cs`. Avalonia's UI thread **is**
the AppKit main thread on macOS, which is what `MediaPlayer.framework` requires.

**macOS bundle:** `Aurena.Mac/macOS/Info.plist` already declares `CFBundleIdentifier`
`com.damiencgreen.aurena` and `NSPrincipalClass` `NSApplication` — which is exactly what
`MediaPlayer.framework` needs, so **no plist change is required for Phase 2**. The bundle is assembled
by the `BundleMacApp` task / `CreateMacAppBundle` target in `Aurena.Linux/Aurena.Linux.csproj` (~line 534) and
signed by `build-scripts/macos/build-dmg.sh`, which signs **every file in `Contents/MacOS` whatever its
type** — so a flat `.dylib` there is sealed with no script change. Note the script *relocates
directories* out of `Contents/MacOS` into `Resources` (line ~110); a flat file is unaffected.

**Flatpak:** `build-scripts/linux/flatpak/io.github.damiencgreen.Aurena.yml`. App id is
`io.github.damiencgreen.Aurena`. It already declares
`--talk-name=org.freedesktop.Notifications` ("now-playing / errors, if used" — never used).

**Central package management:** a new NuGet dependency needs a `PackageVersion` entry in
`Directory.Packages.props` (Avalonia is pinned at 12.1.2 there; TFM is `net10.0` everywhere via
`Directory.Build.props`).

**House analyzers ship as build errors** — `AURBUS001`/`AURBUS002` (`Aurena.CodeGeneration/BusLaneOwnershipAnalyzer.cs`),
`AURBUS003` (a handler that starts async work must use `SubscribeAsync`), `AURUI001`, `AUREVT001`.

## Architecture

Two seams, not one — they are different questions, and a platform can gain one without the other
(the same reasoning that keeps `IOutputDeviceRate` and `IOutputDeviceVolume` separate):

```
MediaPlayerStateChangedEvent ┐
TrackChangedEvent            ├─► NowPlayingCoordinator ──► INowPlayingBridge ──► Mac / Windows / Linux / Null
MediaEngineTrackPositionChangedEvent                          (hosted)                │
VolumeChangedEvent           ┘                                                        │
                                                                                      ▼
                                          IAudioPlayService  ◄── transport commands (as RemoteWebHandlers does)

MediaPlayerStateChangedEvent ───► SleepInhibitCoordinator ──► ISleepInhibitor ──► Mac / Windows / Linux / Null
```

`NowPlayingCoordinator` is a hosted singleton whose only job is to subscribe — the same shape as
`AudioOutputCoordinator` and `LoudnessGainCoordinator`, activated the same way. **Nothing new is
published on the bus.**

### `INowPlayingBridge` (Aurena.Core)

```csharp
internal interface INowPlayingBridge
{
    /// What this platform can actually honour. A Null bridge reports None, and the settings
    /// section contributes nothing rather than offering dead switches.
    NowPlayingCapabilities Capabilities { get; }

    /// Claim the OS surface. Idempotent. `acceptCommands` false = show state, ignore media keys.
    void Enable(bool acceptCommands);

    /// Release it completely — clear the metadata AND drop the command handlers. Idempotent.
    void Disable();

    void SetTrack(NowPlayingTrack track);          // metadata + artwork path
    void SetPlaybackState(PlayerState state);
    void SetPositionAnchor(TimeSpan elapsed, TimeSpan duration, bool isPlaying);
    void SetVolume(float? volume, bool isMuted);   // null = do not advertise a volume control

    /// Raised on an arbitrary OS thread. The coordinator translates to IAudioPlayService.
    event EventHandler<NowPlayingCommand>? CommandReceived;
}
```

`NowPlayingTrack` is an immutable record carrying title, collection name, artist, track number,
duration and `ArtworkPath` — built by the coordinator from `TrackChangedEvent`'s snapshot so no
back-end ever touches a live aggregate.

### Rules the coordinator owns (decided, do not re-litigate)

1. **Position is an anchor, not a stream.** Push `SetPositionAnchor` on track change, play, pause and
   seek — **never** on every `MediaEngineTrackPositionChangedEvent` tick. All three OS APIs interpolate
   the bar themselves from an anchor; MPRIS deliberately emits no property change for `Position` and
   has a `Seeked` signal for exactly this.
2. **Convert out of percent once, here.** `Position` is 0–100 of real duration, so
   `elapsed = percent / 100 × Duration`. Each back-end then owns only its own unit (microseconds for
   MPRIS, `TimeSpan` for the other two).
3. **Only advertise a volume control while `AudioVolumeSource` is `App`.** Under bit-perfect output the
   fader drives the DAC's own volume — an OS slider would fight the hardware. Pass `null` otherwise.
4. **Enabled state is coordinator lane state.** A single flag read and written only inside its own
   handlers (so `AURBUS002` is satisfied); while disabled, every push is dropped at the top of the
   handler before it reaches the bridge.
5. **`SubscribeAsync`, always.** See the hazard in Risks.

### What "off" has to mean

Tearing down is not "stop pushing". A bridge that stops updating but leaves its command handlers
registered **still swallows the media keys** — a half-off state worse than either end. So `Disable()`
must: clear `nowPlayingInfo` and remove the `MPRemoteCommandCenter` targets (macOS); release the bus
name (Linux); set the SMTC's own `IsEnabled` to false (Windows — the API has the switch built in).

## Phases

Each phase is its own commit, red-first per CLAUDE.md. Branch: `feature/os-media-integration`.

### Phase 1 — Seams, coordinators, Null back-ends, settings (no OS code) ✅ DONE

Pure C#. Every decision above is made and tested here, verifiable on any machine.

1. `Aurena.Core/Playback/INowPlayingBridge.cs` + `NowPlayingCapabilities` (flags: `NowPlaying`,
   `TransportCommands`, `Volume`, `Seek`) + `NowPlayingTrack` + `NowPlayingCommand`
   (`Play`/`Pause`/`Toggle`/`Next`/`Previous`/`Stop`/`SeekTo(TimeSpan)`).
2. `Aurena.Core/Playback/ISleepInhibitor.cs` — `Acquire()` / `Release()`, idempotent.
3. `NullNowPlayingBridge` / `NullSleepInhibitor` — report `None`, do nothing.
4. `Aurena.App/Hosts/NowPlaying/NowPlayingCoordinator.cs` — the four `SubscribeAsync` handlers, the four
   rules above, and `CommandReceived` → `IAudioPlayService` (mirroring `RemoteWebHandlers`, including
   publishing `VolumeChangedEvent` after a volume write).
5. `SleepInhibitCoordinator` — `MediaPlayerStateChangedEvent` only: acquire on `Playing`, release
   otherwise.
6. `OsIntegrationSettings` (`SectionName`, `ShowNowPlaying`, `RespondToMediaKeys`, `PreventSleep`, **all
   defaulting to `false`**) + `OsIntegrationSettingsChangedEvent` (public, `IIntegrationEvent`, a
   past-tense notification so **no** `IAppCommand` — it is integration because
   `SettingsPersistenceService.Register<T>` names it concretely) + `OsIntegrationSettingsCoordinator`,
   registered through the 5-step pattern above.
7. `SettingsSectionCategory.OsIntegration`, declared **after `Connectivity`**, added to
   `GeneralEditorViewModel`'s `base(sections, …)` list. One line each.
8. `OsIntegrationSettingsViewModel` (`ISettingsSection`, `Category = OsIntegration`) + `…View.axaml` + a
   `RegisterTemplate` line in `HostSettingsSectionTemplates.cs`. Three checkboxes; *respond to media
   keys* is disabled while *show in Now Playing* is off (mind the `ToolTip.ShowOnDisabled` gotcha).
   The section reports nothing to configure when `Capabilities == None`.
9. Platform-selected DI registration alongside the audio seams, all four arms — with only Null wired
   for now.

**Red-first tests** (against a fake bridge recording calls — the shape that worked for the share
mounters):

- A position tick alone pushes **no** anchor; a seek, a play, a pause and a track change each push
  exactly one.
- Percent→elapsed conversion: 50% of a 4-minute track is 2 minutes.
- `VolumeChangedEvent` with `Source = Device` pushes `null` volume; with `App` pushes the value.
- Disabling mid-playback calls `Disable()` once and drops all subsequent pushes; re-enabling calls
  `Enable()` and re-pushes current state (so the tile is not blank until the next track).
- `RespondToMediaKeys = false` calls `Enable(acceptCommands: false)`.
- A `Next` command reaches `IAudioPlayService.SkipNextTrack()`; a volume command also publishes
  `VolumeChangedEvent`.
- Stopped signal (`TrackIndex = -1`, null collection) clears rather than throwing.

**Acceptance:** solution builds, all suites green, the OS Integration section appears in General Settings with
three unticked boxes, and toggling them changes nothing observable yet.

#### As built (2026-09-27)

> **Superseded (platform heads, step 2):** there is no `Aurena.Platform.Windows` project, reflective load or
> `StageWindowsMediaSurface` target any more, and no `BuildWindowsMediaSurface` switch. The Windows head
> (`Aurena.Windows`) now targets `net10.0-windows10.0.17763.0` itself and holds `WindowsNowPlayingBridge` (the SMTC
> code), `WindowsMediaCommands` and `WindowsSleepInhibitor`; each head registers its own bridge and sleep
> inhibitor through `PlatformIntegration`, and `Aurena.App` keeps only the seam and the null arms. The 24 MB of
> projections ship in the Windows head's own output. The platform version is 17763 rather than 19041 because
> `System.Reactive` offers a `net6.0-windows10.0.19041` asset that would pull the whole WindowsDesktop runtime
> into the head. The sections below describe the design as first built.


Solution builds; whole suite green (Aurena.Tests 1378 passed, every other project 0 failed). The **OS Integration**
section was verified on screen: it renders at the top of General (above Workflows and SMTP), the three
switches read Off, *respond to the media keys* is greyed until *show what's playing* is on, and the round
trip persists `OsIntegration: { ShowNowPlaying, RespondToMediaKeys, PreventSleep }` into the user's
`appsettings.json`. Quit still profiles at ~380 ms — the teardown adds nothing measurable.

The coordinator's five load-bearing rules were each confirmed by mutation (break it, watch the named test go
red, restore): anchor-per-tick, volume-source gating, "off" that releases rather than going quiet, the
re-push on re-enable, and the percent→real-time conversion.

Files: `Aurena.Core/Playback/{INowPlayingBridge,ISleepInhibitor,NowPlayingCapabilities,NowPlayingCommand,
NowPlayingTrack}.cs`; `Aurena.App/OsIntegration/*` (settings + event, both Null back-ends, both coordinators,
the section VM + view, `OsIntegrationServiceCollectionExtensions`); `Aurena.Tests/OsIntegration/*`.

**Deviations from the plan above — all deliberate, none re-litigate a decision:**

1. **`OsIntegrationSettingsChangedEvent` is `internal` + `IDomainEvent`**, not public + integration. Both
   concrete subscribers (the two coordinators) live in the host beside it, and per CLAUDE.md a *generic*
   `AddSettingsPersistence<T>` subscriber does not make an event integration. Same shape as
   `WorkflowsSettingsChangedEvent`.
2. **No `OsIntegrationSettingsCoordinator`.** The live singleton it would keep current has no reader: both
   coordinators subscribe to the changed event themselves and seed from the singleton once in their
   constructor — `LoudnessGainCoordinator`'s shape exactly. Adding a third subscriber to keep a value
   nobody reads would have been pure addition.
3. **Everything platform-facing lives in `Aurena.App/OsIntegration/`**, not `Aurena.Audio`: the seams are in Core, but
   the back-ends belong beside `Aurena.Mac.csproj`, which is what builds the macOS bundle the shim goes into.
   Phase 2's `MacNowPlayingBridge` + its P/Invoke surface go here.
4. **The settings section always contributes**, rather than vanishing when `Capabilities == None`. The
   switches are the user's *intent* and are worth remembering on a machine that cannot act on them yet; a
   `WarningLine` says so in words. That keeps the "no dead switches" rule (nothing silently does nothing)
   without a section that is invisible on every platform until Phase 2, and needs no rework when a real
   back-end lands — the note simply stops showing.
5. **`SetTrack` takes `NowPlayingTrack?`** — null is the stopped signal — rather than a separate clear verb.
6. **`NowPlayingCommand` gained `SetVolume(float)`**; the plan's own test list implied it and MPRIS has a
   settable `Volume`. It is a value type with named factories, so a back-end raising one from a native
   callback allocates nothing.
7. **`ISleepInhibitor` gained `IsSupported`** — the section needs it to explain itself.
8. **Teardown is wired now, not later.** Both coordinators have an `internal ShutDown()` (subscriptions
   dropped first, then the release) reached through `IServiceProvider.ReleaseOsIntegrationSurfaces()`, called
   from `ShutdownOrchestrator` just before the audio release and with no status line of its own. `internal`
   rather than `public` for the same reason `AudioOutputCoordinator.ShutDown` is: it writes lane state from
   the quit path, which AURBUS002 correctly refuses to accept from a public entry point.

### Phase 2 — macOS (`MediaPlayer.framework` via the shim) ✅ DONE

1. `Aurena.Mac/macOS/shim/AurenaMediaShim.m` (+ header) — a flat C ABI over `MPNowPlayingInfoCenter` and
   `MPRemoteCommandCenter`: `aurena_np_enable(bool acceptCommands)`, `aurena_np_disable()`,
   `aurena_np_set_track(...)`, `aurena_np_set_state(int)`, `aurena_np_set_anchor(double, double, bool)`,
   `aurena_np_set_volume(...)`, and `aurena_np_set_command_callback(fn)` taking a plain function
   pointer the C# side supplies via `[UnmanagedCallersOnly]`. The shim owns **all** dispatching to the
   main queue, so no C# caller has to think about it.
2. Build it in the `CreateMacAppBundle` path (`clang -dynamiclib -framework MediaPlayer -framework
   AppKit`, `arm64` + `x86_64`), output into `Contents/MacOS/libAurenaMediaShim.dylib`.
3. `Aurena.Audio/MacNowPlaying.cs` (or `Aurena.Core/Platforms/`) — the `INowPlayingBridge`
   implementation plus one declared P/Invoke surface, in the `MacCoreAudio.cs` style.
4. `MacSleepInhibitor` — `IOPMAssertionCreateWithName` /
   `IOPMAssertionRelease` with `kIOPMAssertionTypePreventUserIdleSystemSleep` (plain IOKit C, **no
   shim needed**; display may still sleep, which is what we want).
5. Wire both into the macOS DI arm.

**Acceptance:** tick the toggles, play a track, and the Control Centre tile shows title/artist/artwork
with a moving bar; F8 pauses; the tile disappears when the toggle is cleared. Then **build a signed
DMG and confirm the seal still passes** — the first thing to check after adding a dylib.

#### As built (2026-09-27)

Solution builds; whole suite green (Aurena.Tests 1395 passed, 0 failed, 17 skipped). The dylib comes out
universal (`x86_64` + `arm64`) against MediaPlayer/AppKit/Foundation with an `@loader_path` install name, so
it resolves beside whatever loaded it in the bundle and out of it. A signed DMG was built and **the seal
passes** — `valid on disk`, `satisfies its Designated Requirement`, with the shim ad-hoc signed like every
other file in `Contents/MacOS`, so `build-dmg.sh` needed no change for a new file type. Damien confirmed the
surface working on his Mac. The per-item acceptance walk (artwork in the tile, F8, the tile going away on
toggle-off) is not individually recorded here, and the second-Mac download test is still the outstanding
check — the same one the bundle-seal work is waiting on.

Files: `Aurena.Mac/macOS/shim/AurenaMediaShim.m`; `Aurena.App/OsIntegration/{MacMediaShim,MacNowPlayingBridge,
MacSleepInhibitor}.cs`; `Aurena.Tests/OsIntegration/MacMediaShimTests.cs`; three targets in `Aurena.Mac.csproj`
and the macOS arm of `OsIntegrationServiceCollectionExtensions`.

**Deviations from the plan above — all deliberate:**

1. **No `aurena_np_set_volume`.** `MPRemoteCommandCenter` has no volume command and
   `MPNowPlayingInfoCenter` no volume key — the level in that tile is the *system's*, not Aurena's. So the
   bridge does not advertise `NowPlayingCapabilities.Volume` and `SetVolume` is a documented no-op. The
   volume-source gating rule Phase 1 owns still matters; macOS is simply a platform where it never fires.
2. **No separate header file** for the shim (the plan said "+ header"). Nothing `#include`s it — the managed
   side reaches the ABI through `DllImport`, so a header would have been a second copy of the contract to
   keep in step. The exported surface is declared at the top of the `.m` itself.
3. **A `[UnmanagedFunctionPointer]` delegate, not `[UnmanagedCallersOnly]`.** The latter needs `unsafe`,
   which this codebase's native surfaces deliberately stay free of. The cost is that the bridge must hold
   the delegate alive for the life of the singleton — commented where it is held, because a collected
   delegate leaves macOS calling freed memory on the next key press.
4. **`aurena_np_clear_track`** is a verb of its own rather than a null-track push, because the ObjC side
   clearing the dictionary and the managed side passing six null arguments are not the same operation.
5. **Capability is gated on `File.Exists`, not on a load attempt.** A build without the shim
   (`BuildMacMediaShim=false`, or an older publish) reports no capability and the settings section explains
   itself, rather than throwing `DllNotFoundException` at whoever ticks the first toggle. It also keeps
   MediaPlayer.framework off the launch path: the `dlopen` happens on the first `Enable`, not at start-up,
   for a feature that is off by default.
6. **`IntermediateOutputPath` is spelled at target-execution time**, in `Inputs`/`Outputs` and a
   target-scoped `PropertyGroup` — never baked into an evaluation-time property. An SDK-style project
   imports the SDK targets *after* its own body, so an evaluation-time read resolves against an empty
   prefix and writes the dylib to the repository root.
7. **`MacSleepInhibitor` nests its own `IOKit` class** rather than adding a file beside `MacCoreAudio`: one
   class asks for this surface, where `MacCoreAudio` exists because two do. Plain IOKit, no shim — the two
   calls take a CoreFoundation string each and return an integer, so there is no Objective-C to bridge.

### Phase 3 — Linux (MPRIS2 + portal inhibit) ✅ BUILT (unverified on Linux)

1. Add `Tmds.DBus` to `Directory.Packages.props` and reference it from the implementing project.
2. `LinuxNowPlayingBridge` — own `org.mpris.MediaPlayer2.<id>`, serve `/org/mpris/MediaPlayer2` with
   `org.mpris.MediaPlayer2` (`Identity`, `DesktopEntry`, `CanQuit`, `CanRaise`) and
   `org.mpris.MediaPlayer2.Player` (`PlaybackStatus`, `Metadata`, `Position`, `Volume`, `CanGoNext`…;
   methods `Play`/`Pause`/`PlayPause`/`Next`/`Previous`/`Stop`/`Seek`/`SetPosition`; the `Seeked`
   signal).
   - **Bus name:** Flatpak's default session-bus policy only permits owning
     `org.mpris.MediaPlayer2.$FLATPAK_ID`, so read `$FLATPAK_ID` at startup and use
     `org.mpris.MediaPlayer2.io.github.damiencgreen.Aurena` when set, falling back to
     `org.mpris.MediaPlayer2.Aurena` otherwise. Set `DesktopEntry` to match the installed `.desktop`
     basename or the shell shows no icon.
   - Metadata keys: `mpris:trackid` (an object path), `mpris:length` (**microseconds**),
     `mpris:artUrl` (a `file://` URI — `--filesystem=host` already makes the path visible),
     `xesam:title`, `xesam:artist` (an **array**), `xesam:album`, `xesam:trackNumber`.
3. `LinuxSleepInhibitor` — `org.freedesktop.portal.Inhibit` (works inside the Flatpak; logind is the
   non-sandboxed fallback).
4. Keep the bridge active in kiosk mode — MPRIS is how a phone controls the Pi 5 over KDE Connect
   without RemoteWeb being reachable.

**Acceptance:** `playerctl status` / `playerctl metadata` report correctly and `playerctl play-pause`
drives Aurena; the GNOME or Plasma panel widget shows the track; `dbus-monitor` shows a `Seeked` signal
on seek and no `Position` property spam. Verify in a Flatpak run, not just a `dotnet run`.

#### As built (2026-09-27)

Solution builds; whole suite green (Aurena.Tests 1435 passed, 40 of them new). **No Linux machine has run
this** — everything below is reasoned and unit-tested, and the acceptance walk (`playerctl`, a panel widget,
`dbus-monitor`, a Flatpak run) is still entirely outstanding. That is the same gap `WindowsShareMounter` has,
except here the hardware is reachable: the Pi 5 is the obvious first target.

Files: `Aurena.App/OsIntegration/{MprisProtocol,MprisState,MprisPlayerObject,MprisNowPlayingBridge,
LinuxSleepInhibitor}.cs`; `Aurena.Tests/OsIntegration/{MprisProtocolTests,MprisStateTests}.cs`; the Linux arm
of `OsIntegrationServiceCollectionExtensions`; a pinned `Tmds.DBus.Protocol` in `Directory.Packages.props`
and `Aurena.Linux.csproj`; `--own-name` in the Flatpak manifest. Commits `a6767be6` (MPRIS) and `9bafaa19` (inhibit).

**Deviations from the plan above:**

1. **`Tmds.DBus.Protocol`, not `Tmds.DBus`** — the significant one. `Avalonia.FreeDesktop` 12.1.2 already
   resolves `Tmds.DBus.Protocol` 0.94.1, so it is loaded on Linux whatever we do: using it adds no package,
   and keeps **one** D-Bus stack in the process rather than two libraries holding two connections to the same
   bus. The cost is hand-written marshalling instead of generated proxies — about two hundred lines. The
   watch-item this creates is real and recorded in `Directory.Packages.props`: the version is Avalonia's to
   move, and the API is not stable across its own minors (`Connection` became `DBusConnection`), so an
   Avalonia bump wants `MprisNowPlayingBridge` rebuilt rather than merely restored. If that coupling ever
   bites, `Tmds.DBus` is still the fallback and only these files change — the seam does not.
2. **Split four ways** (`MprisProtocol` / `MprisState` / `MprisPlayerObject` / the bridge) rather than one
   `LinuxNowPlayingBridge`, because a Mac has no session bus to stand a test against. Everything that can be
   decided without one is, and is tested: bus name, desktop entry, units, track paths, art URLs, playback
   status, member mapping, the whole `Metadata` dictionary, and position interpolation. Only name ownership
   and signal emission need a real bus.
3. **`MprisState` is an immutable snapshot swapped whole**, which is how the thread boundary is settled with
   no lock: pushes arrive on the coordinator's bus lane, replies are answered on the connection's read
   thread, and a reader can never see one track's title beside the next one's duration.
4. **`Seeked` is inferred, not told.** The seam carries no reason for an anchor — it is pushed on a track
   change, a play, a pause and a seek alike — but MPRIS wants `Seeked` only for a discontinuity. So the jump
   is measured against where interpolation already had playback (threshold: 1s). Deliberately local to this
   back-end: widening the seam would put a Linux concern in Core, and macOS has no use for it.
5. **`Volume` is reported at full scale and writes refused** when the level is not Aurena's. MPRIS makes the
   property mandatory, so there is no way to advertise it inert the way `NowPlayingCapabilities` can; under
   bit-perfect output the alternative is the desktop fighting the DAC.
6. **`CanControl` carries the media-keys toggle**, which turned out to be exactly the specification's own
   "show this, offer no buttons" — so the second switch needed no invention on this platform.
7. **`Quit` and `Raise` are advertised false and do nothing.** Quitting belongs to the shutdown sequence, and
   raising needs a window the bridge has no business knowing about. Worth revisiting: clicking a panel widget
   to focus the app is the one thing a Linux user will expect and not get.
8. **No logind fallback**, though the plan named one. The portal is the only mechanism that works the same
   inside the Flatpak and out, and a second untested path doubles the surface that has never run. The failure
   mode is benign and identical to the Mac's refused assertion — the machine sleeps as it would have. Add it
   if a real machine turns out to have no portal.
9. **Flags are `IDLE`, so the display does not stay free to sleep** as it does on macOS. Linux has one idle
   timer driving both; `SUSPEND` would additionally block a deliberate suspend, which is further from the Mac
   behaviour, not closer.
10. **`--own-name` added to the Flatpak manifest** even though the default session-bus policy already permits
    `org.mpris.MediaPlayer2.$FLATPAK_ID`. It costs nothing and it is the only line in that file that tells a
    reader the name is constrained at all.

### Phase 4 — Windows (SMTC) ✅ BUILT (unverified on Windows)

1. A new `Aurena.Platform.Windows` project targeting `net10.0-windows10.0.19041.0` for the CsWinRT
   projections, holding `WindowsNowPlayingBridge`. The host stays `net10.0` and loads it on Windows
   only (the alternative — hand-rolled COM interop over the SMTC vtables to stay single-TFM — is on
   the table if the load-time indirection proves worse than the interop).
2. Obtain the controls via `ISystemMediaTransportControlsInterop.GetForWindow(hwnd)`; Avalonia yields
   the handle from `TopLevel.TryGetPlatformHandle()`. **Decide which window owns them** and re-bind
   when the mini-player swaps it — `WindowStatePersistence` already manages two windows.
3. `SetThumbnail` via `RandomAccessStreamReference.CreateFromFile`; `SetTimelineProperties` for the
   anchor; `IsEnabled = false` is `Disable()`.
4. `WindowsSleepInhibitor` — `SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED)`.

**Acceptance:** the media overlay above the volume flyout shows the track and its buttons work.
**Damien has no Windows machine to hand** — expect the same gap as `WindowsDiscService` and
`WindowsShareMounter`: pure logic tested, the hardware path unrun until a Windows box is available.

#### As built (2026-09-27)

Solution builds; whole suite green (Aurena.Tests 1450 passed, 15 of them new, all three load-bearing mappings
mutation-checked). **No Windows machine has run this** — same gap as `WindowsDiscService` and
`WindowsShareMounter`, and unlike Linux the hardware is not reachable, so this arm stays unverified until a
Windows box is.

What *was* verified here, because it turned out to be verifiable on a Mac: the projections cross-compile
(`EnableWindowsTargeting`), so the SMTC code is type-checked on every build; a `win-x64` cross-publish stages
all three assemblies; and an `osx-arm64` publish leaks none of them while still getting its dylib.

Files: `Aurena.Platform.Windows/{Aurena.Platform.Windows.csproj,SmtcNowPlayingBridge.cs}`;
`Aurena.App/OsIntegration/{WindowsMediaCommands,WindowsNowPlayingBridge,WindowsSleepInhibitor,OsWindowHandle}.cs`;
`Aurena.Tests/OsIntegration/WindowsMediaCommandsTests.cs`; two blocks in `Aurena.Windows.csproj`; the Windows DI arm;
one call in `App.axaml.cs`. Commit `1cbda568`.

**Decisions, including the two the plan left open:**

1. **Separate project + reflective load**, not hand-rolled COM and not a multi-targeted host. `NU1201` is
   real (confirmed), so a `net10.0` host cannot reference a `net10.0-windows` project; `SkipGetTargetFrameworkProperties`
   is what lets it *build* one anyway. Multi-targeting the host was rejected on blast radius — it would touch
   every publish and bundle target, resolve ten plugin references twice, and double Mac build time for one
   class. Hand-rolled COM was rejected for needing a synthesised vtable to receive a button press, which is
   the exact shape the macOS shim was bought to avoid.
2. **Lazy load, mirroring `MacNowPlayingBridge`.** `File.Exists` in the constructor, `Assembly.LoadFrom` on
   first `Enable`. `Capabilities` answers without loading, because the settings section needs it first. The
   saving is larger here than on the Mac: the projections are **23.7 MB**.
3. **⚠ SIZE: +24.2 MB on the Windows zip** (`Microsoft.Windows.SDK.NET.dll` 23.7 MB + `WinRT.Runtime.dll`
   0.5 MB) for one now-playing card. Not yet addressed. The options, cheapest first: leave it (the zip already
   carries a trimmed GStreamer and is the largest artefact anyway); generate a **custom CsWinRT projection**
   limited to `Windows.Media`, which should cut it to a few hundred KB but is real build machinery; or enable
   trimming, which trims that assembly hard but is risky on an Avalonia app. `BuildWindowsMediaSurface=false`
   publishes without it today, and the bridge then reports no capability.
4. **The HWND question, settled on the handle.** SMTC is per-window, and the window changes twice (splash →
   shell → mini-player). The handle is re-read on every claim and a changed one means a **new** claim, which
   covers both cases with one rule. `OsWindowHandle` records it from the shell on the UI thread, because
   `TryGetPlatformHandle` wants that thread while the bridge runs on the bus lane — and a blocking hop from
   the lane to the UI thread is how you deadlock against a UI thread waiting on the bus.
5. **The mappings live in the host, keyed on `int`.** `Aurena.Tests` cannot reference a `net10.0-windows`
   project, so anything left in that assembly is untestable anywhere. Pulling the rules across the boundary is
   what gives this arm tests at all — the same trade `MacMediaShim` makes against the Objective-C shim. The
   numbers are Windows' COM ABI values, written as literals so a renumbering fails loudly.
6. **`WindowsSleepInhibitor` stays in the host.** `SetThreadExecutionState` is plain kernel32 and needs no
   projections. Only the overlay justifies the platform TFM, and nothing else should drift into that assembly.
   `ES_SYSTEM_REQUIRED` without `ES_DISPLAY_REQUIRED`, so the screen is still free to sleep — matching macOS,
   and closer to a listener's intent than the Linux arm can manage.
7. **Thumbnails via `CreateFromUri`**, not `CreateFromFile`, which would need the asynchronous
   `StorageFile.GetFileFromPathAsync` inside a synchronous push. Windows resolves the `file://` URI itself,
   off this thread.
8. **No volume**, as on macOS: the overlay carries no fader, so the capability is not advertised and
   `SetVolume` is a no-op.
9. **The project is compiled on every build, everywhere**, not only on Windows — that is the point of
   `EnableWindowsTargeting`, and it is what stops this arm rotting unnoticed on the machine it is written on.
   Only the staging is Windows-conditioned, and it takes three assemblies **by name**: the staging directory
   also holds `Aurena.Core` and the `Microsoft.Extensions` assemblies, and copying those over the host's own
   would silently pin the app to whatever this side resolved.

## Testing without the OS in the loop

Phase 1 is fully testable with a fake `INowPlayingBridge` that records calls — the whole design
(anchoring, percent conversion, volume-source gating, enable/disable) is asserted there, on any
machine. Phases 2–4 add a thin translation layer each; keep any argument- or payload-building logic in
pure functions so it can be unit-tested the way `MacShareMounter`'s arg-builders are, leaving only
"does the OS accept this" for hardware verification.

## Risks / watch-items

- **⚠ `MediaPlayerStateChangedEvent` is published with `PublishSync`**, which runs *sync* handlers
  inline on the engine's own thread. A coordinator using `Subscribe` would make a blocking
  Objective-C or D-Bus call **on the audio thread** every play/pause. Use `SubscribeAsync`, which stays
  queued even under `PublishSync`. `AURBUS003` forces this anyway — do not suppress it.
- **macOS does not infer play state.** Set `playbackState` on every play and pause, or the media keys
  keep going to Music. This is the single most commonly reported macOS now-playing bug.
- **`MediaPlayer.framework` calls must be on the AppKit main thread.** The shim owns the
  `dispatch_async` hop so this cannot be got wrong per-call site.
- **Load the framework on first play, not at startup** — it is a real `dlopen`, and the same goes for
  opening the D-Bus connection. Neither belongs on the startup critical path.
- **Keep teardown out of the quit path's way.** Clearing the info centre and releasing the bus name are
  both non-blocking; fold them into the existing shutdown sequence and add no second settle poll.
  Cmd+Q is already 84% Avalonia's detach recursion.
- **Decode artwork off the UI thread** — only the info-centre assignment needs the main thread.
- **A new dylib inside the bundle touches the seal.** The script already signs everything in
  `Contents/MacOS`, but verify a signed DMG in Phase 2; an unsealed bundle is what produced "Aurena is
  damaged".
- **Two gaps the OS widget will expose:** there is no per-track artist, so the artist line shows the
  album artist; retro collections have no artwork, so those tiles fall back to a generic icon. Both are
  known deferrals, but a Control Centre tile makes them visible in a way the in-app UI does not.

## Definition of done (whole feature)

- Three toggles in General Settings → OS Integration, defaulting off, each taking effect live in both
  directions with no restart.
- Turning everything off leaves the OS with no Aurena now-playing entry **and** no claim on the media
  keys.
- macOS verified on Damien's Mac **and** the second Mac, from a signed DMG whose seal passes.
- Linux verified from a Flatpak run via `playerctl` and a panel widget.
- Windows implemented and unit-tested; hardware verification explicitly deferred and recorded.
- Defaults flipped to on only after the second-Mac verification.

## Deliberately not in this plan

Investigated and worth doing later, each its own feature: desktop track-change notifications (the
Flatpak hole is already declared and unused — largely redundant on macOS/Windows once the OS draws its
own card); file and `aurena://` activation (Avalonia 12.1.2 already ships `IActivatableLifetime`,
`ActivationKind`, `FileActivatedEventArgs` and `ProtocolActivatedEventArgs`, so it is declaration work,
not interop); Windows taskbar thumbnail buttons and jump lists; a macOS AppleScript dictionary and App
Intents (the same verbs the MCP assistant already exposes, through another front door); a Spotlight
importer and Quick Look generator for `.sid`/`.ay`; and a GNOME Shell search provider over the global
search that just landed.
