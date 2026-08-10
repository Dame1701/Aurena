# Bug log

Post-mortems for non-obvious bugs, with the diagnostics used to catch them — so a recurrence can be
re-instrumented quickly instead of re-derived from scratch. Newest first.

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
   `~/Library/Application Support/Aurena/appsettings.json` (NOT the solution copy — `StartupBootstrap`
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
