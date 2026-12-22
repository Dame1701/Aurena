# First-run onboarding wizard — implementation plan

## Goal

When a fresh install has **no media pools**, guide the user through a short, click-through tour that
(1) gets their first media folder in, (2) kicks off the scan, and (3) shows them where the media will
land — the Scan, Albums and Retro tabs — with on-screen indicators pointing at each. The tour must
**only ever appear on a genuine first run** and never resurface once dismissed or once a library exists.

Non-goals: network (SMB/NFS) pools in the wizard (local folder only — matches the editor's fresh-draft
behaviour); re-running the tour on demand (a "replay tour" affordance is a later nicety, not this pass).

## Design decisions

1. **Canvas = `IShellOverlay`.** The tour is a full-window overlay VM contributed via DI + a
   `DataTemplates.RegisterTemplate` mapping, stacked above the whole shell — the exact mechanism the
   kiosk menu already uses (`KioskControlsViewModel`, `Plugins/Core/Kiosk.Plugin`). No shell changes
   needed to host it; the overlay owns its own click-through and dismissal.

2. **Steps are *contributed*, not hardcoded** (`docs/CLAUDE.md`: never hardcode one plugin's feature
   into another's UI; a plugin's absence removes functionality, not correctness). The Albums and Retro
   "your media lands here" steps are contributed by those plugins. Remove the Retro plugin → its step
   simply isn't in the tour. The welcome + pick-folder + scan steps are core (the pool and the Scan hub
   are host/Core concerns).

3. **The authority for "show it?" is a persisted one-shot flag, not pool-count.** Pool-count is only the
   *initial* condition. See the trigger section — this is what makes it correct even against the current
   gap where the last-pool delete guard lives only in the editor.

## New components

### Contract (contributed steps)

`Aurena.Extensibility/IOnboardingStep.cs` — contracts only, no behaviour (sits alongside
`IPostScanContributor`):

```csharp
public interface IOnboardingStep
{
    int Order { get; }          // global sort key across all contributors
    string Title { get; }
    string Body { get; }
    string AnchorKey { get; }   // which on-screen control to spotlight (see anchor registry)
}
```

A plugin contributes one by registering `services.AddSingleton<IOnboardingStep, AlbumsOnboardingStep>()`.

### Anchor registry (spotlight targeting)

`Aurena.UI/Onboarding/OnboardingAnchors.cs` — an attached property + a small static key→`Visual`
registry:

- `Onboarding.AnchorKey="albums"` on a control registers that `Visual` under the key (and unregisters on
  detach). Applied to the Albums/Retro/Scan **tab buttons** in the plugin-strip item template, and to the
  Scan hub's live counter.
- The overlay resolves a key to the target's window-space `Rect` via `TransformToVisual`, so it can place
  the spotlight cut-out and callout card. It re-resolves on window resize / layout change.

`AnchorKey` string constants live with the contributors so nothing stringly-couples across the boundary
(the Albums plugin owns `"albums"`, contributes the step *and* stamps the attached property on its tab).

### Overlay VM + view

- `Aurena.UI/Onboarding/OnboardingOverlayViewModel.cs : ViewModelBase, IShellOverlay`
  - Collects `IEnumerable<IOnboardingStep>`, orders by `Order`, prepends the core steps.
  - State: `IsActive`, `CurrentIndex`, `CurrentStep`, `CurrentAnchorRect`.
  - Commands: `NextCommand`, `BackCommand`, `SkipCommand`, `FinishCommand`.
  - Per-step side effects (pick folder → create pool → switch tab → start scan) run as the step is
    *entered* — see the sequence table. All UI-thread work marshalled via `ViewModelBase` (`OnUi`).
  - `IsActive` is false until the coordinator activates it, so the overlay is inert (transparent,
    hit-test-none) the rest of the time.
- `Aurena.UI/Onboarding/OnboardingOverlayView.axaml` — a scrim with a spotlight cut-out over
  `CurrentAnchorRect`, plus the callout card (Title / Body / Back·Next·Skip). Registered via
  `DataTemplates.RegisterTemplate(typeof(OnboardingOverlayViewModel), typeof(OnboardingOverlayView))`.

### Trigger + durable flag

- `Aurena.Core/Configuration/OnboardingSettings.cs` — `{ const SectionName = "Onboarding"; bool Completed; }`,
  persisted through `SettingsPersistenceService` exactly like `BackupSettings`. The store is the
  user-writable `AurenaPaths.SettingsFilePath` (`%LocalApplicationData%/Aurena.App/appsettings.json`), **not**
  the SQLite DB — chosen deliberately so a user can hand-edit / delete the `"Onboarding"` section to
  replay the tour, and so it's independent of the media library's store. Wire it with an
  `OnboardingSettingsChangedEvent` + `Register<OnboardingSettingsChangedEvent>("Onboarding", (e,s) =>
  s["Completed"] = e.Completed)`, mirroring the `Crossfade`/`Theme` sections; it reads back at startup via
  `IConfiguration` (`configuration["Onboarding:Completed"]`).
- `Aurena.App/Onboarding/OnboardingCoordinator.cs` — evaluates the gate once, from the shell, on window-shown.

## Trigger correctness (the part that must not misfire)

**Show the wizard iff ALL of:**

1. `!OnboardingSettings.Completed` — the real one-shot authority.
2. `pools.Count == 0` — read from `IMediaPoolService.GetAllAsync()` **after** the cache is primed
   (`MediaPoolServiceInitializer` already does this at startup), so never a transient empty.
3. `!AppEnvironment.IsKiosk` — the Pi uses `DefaultMediaPoolSeeder`, not a folder picker.
4. `!AppEnvironment.IsTestMode` — never during automated runs.
5. No config opt-out (`Onboarding:Disabled` in `IConfiguration`) — deployment escape hatch.

**Set `Completed = true` on ANY of:** wizard finished, wizard **skipped**, or the first pool being
created by *any* route. Implement the last as a one-time subscriber to `MediaPoolsChangedEvent`: when
pools transition to ≥1 and `Completed` is false, flip it. Also set it in `DefaultMediaPoolSeeder` (belt
and braces for the Pi). Once true it never flips back — so if a future code path deletes every pool
(today's delete guard lives only in `MediaPoolsEditorViewModel.DeletePoolAsync`, **not** the service),
the wizard does **not** resurrect.

**Why it can't be a plain `IHostedService`:** the pick-folder step needs the folder picker, which needs
the main window + `StorageProvider`; hosted `StartAsync` all run before the window exists. Fire from the
shell on **window-shown / first idle** (`MainWindowView` opened). Ordering is then free — schema
migration, the Pi seeder and the cache prime have all completed by the time the window paints. Guard a
`_hasEvaluated` bool so a re-raised activation can't double-fire.

### Scenario matrix (must all hold)

| Scenario | Completed | Pools | Result |
|---|---|---|---|
| Fresh desktop install | false | 0 | **Shows** |
| Wizard finished / skipped | → true | 0+ | Never again |
| Pi turnkey (config seeder) | seeder sets true | 1 | Suppressed |
| Returning user with library | true | N | Suppressed |
| NAS pool offline | true | 1 | Suppressed (count = existence, not reachability) |
| DB restored from backup | unchanged (still true) | N | Suppressed — flag lives in `appsettings.json`, not the DB, so a library restore never touches it |
| Future bug deletes all pools | already true | 0 | Stays hidden |
| Kiosk / test / opt-out | — | — | Suppressed |

**Defence-in-depth (recommended, cheap):** add a service-level "can't delete the last pool" backstop in
`MediaPoolService.DeleteAsync` so the empty-state/wizard contract is honest at the seam, not just in the UI.

## Step sequence & wiring

| # | Step | Anchor | Side effect on enter |
|---|---|---|---|
| 1 | Welcome — "Let's get your music into Aurena." | none (centred) | — |
| 2 | Pick your folder | pick-folder card | Open OS folder picker (reuse the editor's `StorageProvider.OpenFolderPickerAsync`); on pick → `IMediaPoolService.AddAsync(name, path, isDefault: true)` (auto-name from folder). Cancel → stay on step. |
| 3 | Watch it scan | `"scan"` tab | `Publish(new RequestPluginTabChangeEvent("Scan"))` then `Publish(new StartMediaScanRequestedEvent())`. |
| 4 | Albums live here *(contributed)* | `"Albums"` tab | **switch to the Albums tab** so the real library shows behind the card |
| 5 | Retro lives here *(contributed)* | `"Retro"` tab | **switch to the Retro tab** likewise |
| 6 | Done | none | `FinishCommand` → set `Completed`, deactivate overlay |

Reused events/services, all already present: `RequestPluginTabChangeEvent`, `StartMediaScanRequestedEvent`
(the Scan hub subscribes and self-starts), `IMediaPoolService.AddAsync`, `MediaPoolsChangedEvent`
(re-gates the library tabs automatically). Steps 4/5 are absent whenever their plugin is.

## Build order (each phase its own commit, tests red-first per CLAUDE.md)

1. **✅ DONE — `OnboardingSettings` + persistence + the flag-setter.** `OnboardingSettings` (Core,
   section `"Onboarding"`, `bool Completed`) + `OnboardingSettingsChangedEvent` (Core integration
   notification) + host persistence mapping + `OnboardingCompletionCoordinator` (host, eager-activated
   before window show, mirrors BackupSettingsCoordinator). The coordinator flips `Completed` on the first
   `MediaPoolsChangedEvent` where a pool exists and never flips back. **Decision: no explicit seeder set** —
   the coordinator catches the pool `AddAsync` publishes anyway; the only route it can miss (the Pi
   `DefaultMediaPoolSeeder`, which runs before the coordinator activates) is `IsKiosk`-gated in the trigger,
   and a config-seeded desktop is `pools>0`-gated, so a seeder-side set would be dead code. Tests:
   `OnboardingCompletionCoordinatorTests` (flip/idempotence/zero-pools no-op/mirror) +
   `HostSettingsPersistenceMappingTests.OnboardingEvent_WritesCompletedFlag`. Full suite 797 pass.
2. **✅ DONE — service-level last-pool delete backstop.** `MediaPoolService.DeleteAsync` throws
   `InvalidOperationException` when the target is the only remaining pool (deleting an already-absent id
   stays a harmless no-op). Only caller is the editor, which already guards, so this is pure defence in
   depth. Red-first `Delete_LastRemainingPool_IsRejected_AndPoolSurvives` (confirmed red first); existing
   `Delete_RemovesPoolAndPublishesChange` updated to seed two pools. Full suite 798 pass.
3. **✅ DONE — `OnboardingCoordinator` + trigger gate.** `EvaluateAsync()` publishes
   `StartOnboardingRequestedEvent` (new Core integration command) iff `!Completed && pools==0 && !IsKiosk
   && !IsTestMode && !config["Onboarding:Disabled"]`, fire-once (`_evaluated` guard), kiosk/test/disabled
   short-circuit before touching the pool service. Registered as a singleton; the window-shown call site is
   deferred to phase 7 (needs the overlay to subscribe). `OnboardingCoordinatorTests` is the scenario
   matrix (show + one suppressor per gate + fire-once + kiosk short-circuit). Full suite 806 pass.
4. **✅ DONE — `IOnboardingStep` contract + `OnboardingAnchors` registry.** `IOnboardingStep`
   (`Aurena.Extensibility`, behaviour-free: `Order`/`Title`/`Body`/`AnchorKey`). `OnboardingAnchors`
   (`Aurena.UI/Onboarding/`): attached `AnchorKey` string property + static UI-thread key→`Control`
   registry with `Resolve(key)`; unregisters on key change/clear and on `DetachedFromVisualTree`; a re-key
   never evicts another control that meanwhile claimed the old key. `OnboardingAnchorsTests` covers
   register/resolve/re-key/clear/missing (the detach path needs a live tree → phase 6/7 manual verify).
   Note: static class ⇒ the 2-generic `RegisterAttached<Control, string?>(name, typeof(OnboardingAnchors))`
   overload (the 3-generic form rejects a static owner). Full suite 811 pass.
5. **✅ DONE — overlay VM.** `OnboardingOverlayViewModel : ViewModelBase, IShellOverlay` — **placed in the
   host (`Aurena.App/Onboarding/`), `internal`**, not Aurena.UI: Aurena.UI doesn't reference Aurena.Extensibility
   and shouldn't, whereas the host references both it and Aurena.UI and already homes the other onboarding
   coordinators (matches how ScanHubView/KioskControlsViewModel co-locate). Builds `[welcome, pick, scan] +
   contributed(OrderBy) + [done]`; `IsActive` armed by `SubscribeOnUi<StartOnboardingRequestedEvent>`;
   Next/Back/Skip/Finish + `ChooseFolderCommand`; pick step gates Next until a pool exists; choosing a folder
   → `AddAsync(name,path,true)` → auto-advance; scan step on-enter publishes `RequestPluginTabChangeEvent("Scan")`
   + `StartMediaScanRequestedEvent`; Skip/Finish publish `OnboardingSettingsChangedEvent(true)`. Folder pick is
   a `Func<Task<string?>>? ChooseFolderRequested` delegate (view wires it to StorageProvider; stubbed in tests).
   `OnboardingOverlayViewModelTests` (8) cover inert-until-trigger, pick-gate, pool-create+auto-advance+scan,
   cancel, contributed ordering, skip, finish. VM singleton registered; **`IShellOverlay` contribution deferred
   to phase 6** so the shell never has an overlay without a view. Full suite 819 pass.
6. **✅ DONE (code; visual verify with phase 7) — overlay view + spotlight geometry + DataTemplate + shell
   contribution.** `OnboardingOverlayView.axaml`(.cs) in `Aurena.App/Onboarding/`: a full-window `Canvas` with a
   dim `Path` scrim (`AurenaScrimBrush`) whose geometry is a full-rect + rounded spotlight-rect `GeometryGroup`
   (EvenOdd → hole punched), computed in code-behind from `OnboardingAnchors.Resolve(CurrentAnchorKey)` +
   `TransformToVisual`; callout card (`PanelBackgroundBrush`/`AurenaOverlayBorderBrush`) positioned below the
   spotlight (above if no room, centred if no anchor). Recomputed on `SizeChanged` + the VM's
   `IsActive`/`CurrentAnchorKey`/`StepNumber` changes. Code-behind also wires `ChooseFolderRequested` →
   `StorageProvider.OpenFolderPickerAsync` (same as the editor). DataTemplate registered in `MainWindowView`
   ctor (mirrors EditorsHostView); `IShellOverlay` contribution now added in DI. VM gained `StepProgress` +
   `ShowNext` (the `!IsLastStep && !IsPickFolderStep` gate — a `!` inside a CompiledBinding element Path won't
   compile, so it's a VM property). **Overlay can't activate until phase 7 (no trigger/anchors yet) → eyeball
   after phase 7.** Full suite 819 pass.
7. **✅ DONE (code; app run pending) — final wire-up.** (a) `App.axaml.cs` awaits
   `OnboardingCoordinator.EvaluateAsync()` right after the main window is shown. (b) Every plugin tab is
   stamped generically with `onboarding:OnboardingAnchors.AnchorKey="{CompiledBinding PluginName}"` in the
   `PluginIconTemplate` (`MediaPluginsHostView.axaml`) — no per-plugin hardcoding; the scan step anchors to
   `"Scan"`. (c) `AlbumsOnboardingStep` (order 10, anchor `"Albums"`) + `RetroOnboardingStep` (order 20,
   anchor `"Retro"`) registered as `IOnboardingStep` in each plugin. **Anchor-key convention = the tab's
   `PluginName`.** Full solution builds; suite 819 pass. ► **Visual verify still owed**: run on a first-run
   state (zero pools) to eyeball spotlight placement/resize/click-through, the scan kick, and that completion
   persists so it doesn't reappear.

## Testing

- Trigger gate + flag: pure unit tests, the scenario matrix is the spec.
- Overlay VM: unit tests over a fake bus/pool service (step flow + side effects), `ViewModelBase`
  marshalling covered by the `UiThreadMarshallingAnalyzer`.
- Manual verify (phase 6/7): wipe pools, launch → tour appears; complete it → relaunch, no tour; skip →
  relaunch, no tour; launch with a pool present → no tour; `--kiosk` / `--testmode` → no tour.

## Open questions / deferrals

- **Replay the tour later** (Help menu "Show me around again" → clear `Completed` + re-activate) — deferred.
- **Anchor for a tab that's mid-scroll / off-screen** in a narrow window — v1 can just skip the spotlight
  (show the card centred) if the anchor resolves to a zero/clipped rect.
- **Copy/tone** of the step text — placeholder above; finalise during phase 7.
