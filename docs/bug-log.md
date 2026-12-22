# Bug log

Post-mortems for non-obvious bugs, with the diagnostics used to catch them — so a recurrence can be
re-instrumented quickly instead of re-derived from scratch. Newest first.

---

## 2026-09-20 — macOS reported the download as "damaged" (looked like the missing Developer ID)

### Symptom
A downloaded Aurena.dmg opened to *"Aurena is damaged and can't be opened. You should move it to the
Trash."* The DMG shipped a Read Me telling the user to run `xattr -dr com.apple.quarantine`, and that
did work — so the behaviour was written off as the ordinary price of not paying for an Apple Developer
ID, and the Read Me was treated as the fix.

### Root cause
Not the missing Developer ID. The bundle's signature was **invalid**, not merely untrusted:

```
$ spctl --assess --type execute --verbose=4 Aurena.app
Aurena.app: code has no resources but signature indicates they must be present
```

The .NET SDK ad-hoc-signs the apphost, and that signature references sealed resources — but
`build-dmg.sh` only sealed the bundle on the Developer ID path, so nothing ever produced the
`_CodeSignature` the apphost's signature pointed at. The seal had been skipped because it *failed*,
and it failed because `codesign` treats every file under `Contents/MacOS` as nested code, while a
self-contained .NET publish drops ~670 managed assemblies, two runtime `.json` files and the
`Plugins/`/`Skins/` trees there. Peeling it back one error at a time:

1. `code object is not signed at all … Microsoft.AspNetCore.ResponseCompression.dll` — the signing
   loop only covered `*.dylib`/`*.so`, so every managed assembly was unsigned.
2. After signing those: `bundle format unrecognized, invalid, or unsuitable …
   Contents/MacOS/Plugins/RetroFormats.Plugin` — the plugin folders are named `<Name>.Plugin`, which
   collides with the macOS `.plugin` bundle extension, so `codesign` tried to read each as a bundle
   and rejected it for having no `Info.plist`. A directory cannot be signed as a flat file, so this
   one could not be fixed in place.
3. After moving those out: `code object is not signed at all … appsettings.json` — confirming the
   rule is positional. Nothing in `Contents/MacOS` is exempt by virtue of not being code.

**Why it mattered more than "unsigned":** a *valid* but untrusted signature gets "Apple could not
verify…", which the user clears with right-click → Open. A *broken* one gets "damaged", which
right-click → Open cannot clear at all — so the invalid seal was what forced the terminal command,
not the absent licence. A Developer ID alone would not have fixed it either; the layout blocked any
seal, paid or not.

### Fix
`build-scripts/macos/build-dmg.sh`: stage `Plugins/` and `Skins/` into `Contents/Resources` (step
3b), sign every remaining file in `Contents/MacOS` whatever its type with the main executable last,
seal the bundle on the ad-hoc path too, then `codesign --verify --deep --strict` as a **build gate**
so a future stray file fails the build instead of the user's download. The app finds the relocated
payload via `AurenaPaths.BundledPayloadDirectory`, which falls back to `AppContext.BaseDirectory`
off-bundle and on an older bundle.

### Diagnostics worth keeping
- `spctl --assess --type execute --verbose=4 <app>` — distinguishes *invalid* ("code has no
  resources…") from *untrusted* ("rejected"). `rejected` alone is the correct, healthy state for an
  ad-hoc build; it is not the bug.
- `codesign --verify --deep --strict <app>` — names the first offending subcomponent, one per run, so
  expect to iterate.
- `codesign -dv <app> 2>&1 | grep -E "Identifier|Sealed"` — `Identifier=apphost` with no `Sealed
  Resources` line means the bundle was never sealed; a healthy bundle shows the real bundle id
  (`com.damiencgreen.aurena`) and a `Sealed Resources version=2` count.
- Verify from **inside the mounted DMG**, not the build tree — and confirm the dialogue itself from a
  real download on a second Mac, since a locally built copy carries no quarantine attribute and can
  never reproduce what a user sees.

---

## 2026-08-10 — Retro double-click "phantom advance" (looked like a tune looping its first few ms)

### Symptom
When playing SID/retro tracks, double-clicking a track would sometimes rapidly play a run of *other*
tracks before settling — most visibly a march through consecutive subsongs of the same file (they share a
name, e.g. "Batman, the Movie"), so it *looked* like one tune restarting from 0 forever ("progress bar
starts at 0, moves slightly, starts over"). It "corrected itself" and, crucially, **the number of phantom
advances scaled with how many tracks had already been played that session.**

### Root cause
Handler leak in `Aurena.UI/Behaviors/DoubleClickBehavior.cs`. `HandleCommandChanged` only detached the
`DoubleTapped` handler when the new command value was **null**:

```csharp
if (args.NewValue is ICommand) interactElem.AddHandler(DoubleTappedEvent, Handler);
else                           interactElem.RemoveHandler(DoubleTappedEvent, Handler);
```

When the bound `Command` changed from one non-null command to another — which happens as a list view is
reused and its `DataContext` is repointed to another collection's VM while browsing/playing — it called
`AddHandler` again **without** removing the previous handler. Subscriptions stacked up (one per such
change ⇒ scales with session activity), so a single physical double-click invoked the play command N
times; with the list selection following the now-playing row, each invocation played the *next* row.

### Fix
Always remove-before-add so a non-null→non-null command change nets to zero (one handler max per element):

```csharp
interactElem.RemoveHandler(InputElement.DoubleTappedEvent, Handler);
if (args.NewValue is ICommand)
    interactElem.AddHandler(InputElement.DoubleTappedEvent, Handler);
```

`Handler` is a shared `static` local function, so its delegate identity matches and `RemoveHandler` finds
the existing subscription. (See the commit that added this file for the full change.)

### Why it was hard
The advances presented as an audio/playback bug (retro engine, SID end-of-stream, crossfade/gapless),
but were actually a UI input-plumbing leak. Ruling out the playback engine took most of the effort:
`RetroPcmProvider` end-of-stream comes only from a wall-clock duration timer (can't fire in the first few
ms), the SimpleMixer overrun was already clamped, and no render-thread faults occurred. The tell was that
each reload was a `via load` `MediaEngineTrackChangedEvent` (a *selection*), not a `via advance`
(engine auto-advance), and there was **no** `EndReached`.

### How to re-instrument if it recurs
All diagnostics below were temporary and have been removed; re-add as needed.

1. **Enable debug logging** for the audio + retro paths. The runtime reads
   `~/Library/Application Support/Aurena.App/appsettings.json` (NOT the solution copy — `StartupBootstrap`
   builds config with `SetBasePath(AurenaPaths.DataDirectory)`). Serilog fixes
   levels at startup, so **restart** after editing. Add under `Logging:LogLevel`:
   ```json
   "Aurena.Audio": "Debug",
   "RetroFormats.Plugin": "Debug"
   ```
   This surfaces `AudioPlayService`'s `Playing index {from} -> {to} via {via}` and `Loading track …`
   (the `via` value — `load` vs `advance`/`provider-advance` — is the key discriminator), plus the
   `RoutingMediaPlayerEngine` `Routing: Load/Play/fade …` lines.

2. **Identify the publisher of a track change** — add a stack-trace capture at the single choke point
   `Aurena.Core/MessageBus/PlaybackPublishExtensions.PublishTrackChange`:
   ```csharp
   System.IO.File.AppendAllText(
       System.IO.Path.Combine(AurenaPaths.LogDirectory, "publish-trace.log"),
       $"{DateTime.Now:HH:mm:ss.fff} PublishTrackChange idx={trackIndex} coll='{collection.Name}'\n{Environment.StackTrace}\n\n");
   ```
   This named `RetroTrackListViewModel.PlayAtIndex` ← `DoubleClickedBehavior.Handler` ← a real
   `MouseDevice.MouseDown → DoubleTapped` as the source.

3. **Confirm handler multiplicity** — in `DoubleClickBehavior.HandleCommandChanged`/`Handler`, log the
   element identity (`RuntimeHelpers.GetHashCode(interactElem)`) on every attach and every fire to a
   side file. Multiple `Handler FIRED` for one element per single double-click ⇒ handler leak.

4. **Provider-side (if it really is playback)** — `RetroPcmProvider.EndReached` (log the consumed byte
   count — a tiny count means it ended almost immediately), `RestartSound`, `Seek`, and
   `RetroMediaPlayerEngine.OnSeekRequested`. Absence of `EndReached` during the "loop" proves it is not
   end-of-stream driven.

5. **Live tail** the filtered log while reproducing:
   ```
   tail -f -n 0 "~/Library/Application Support/Aurena/logs/aurena-$(date +%Y%m%d).log" \
     | grep --line-buffered -E "Routing:|Playing index|Loading track|EndReached|Transition|faulted"
   ```

### Related code
- `Aurena.UI/Behaviors/DoubleClickBehavior.cs` — the fix.
- `Aurena.UI/Common/.../RetroTrackListView.axaml` — `DoubleClickedBehavior.Command` /
  `.CommandParameter="{CompiledBinding SelectedItemIndex}"` on the track `ListBox`.
- `Aurena.Audio/AudioPlayService.cs` — `MediaTrackChanged` (`via load`) vs `CommitAdvanceTo` (`via advance`).
- `Aurena.Audio/Engines/RoutingMediaPlayerEngine.cs` — `Routing:` logs, `OnEnginePlaybackFinished`.
