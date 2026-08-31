# Frame-clock playback UI (progress bar + VU meter) — implementation plan

## Goal

Stop the track-progress bar stuttering when the machine is under load, and stop the VU meter behind it
being the thing that loads the machine. Both are today driven by wall-clock timers that push updates
into the dispatcher queue with no relationship to the frame the compositor is about to draw. Move both
onto the **compositor frame clock** so the UI thread does one unit of work per rendered frame instead of
~150 unsynchronised units per second, and so a busy machine degrades by drawing *fewer, still-correct*
frames rather than by queueing a backlog of late ones.

The precedent and rationale already exist in this codebase — `AnimatedHeightContentControl.cs:36-40`
deliberately swapped a `DispatcherTimer` for a frame-clock-driven animation because a UI-thread timer
"beats against the display refresh and backs up behind other UI work". Same disease, same cure, two more
places.

Non-goals: changing what the progress bar or VU meter *look* like; the seek/settle-window semantics in
`PlaybackProgressTracker` (its maths is correct and stays); reworking the GStreamer pipeline beyond the
`spectrum` element's post interval; any new user-facing setting.

## Status

**All phases implemented on `feature/frame-clock-playback-ui` (2026-08-31). 2367 tests pass across every
project. Not yet visually verified — see "Remaining" below.**

Done in one pass, so **P1a was dropped**: the dispatcher-priority stopgap only existed to bridge a gap
between P1 and P4 landing separately, and leaving two different UI-write priorities in the tree would have
been a subtlety with no owner.

Deviations from the plan as written, all deliberate:

1. **P0's X11 logging already existed** — `Program.cs` prints the rendering-mode *candidate list* at
   startup. Avalonia does not expose which candidate actually won, so "log the resolved backend" is not
   implementable as specified and was dropped rather than faked. `--renderdiag` / `AURENA_RENDERDIAG=1` was
   added for the overlays.
2. **P2 took shape 2a** (a purpose-built `PlaybackProgressBar`) rather than 2b/2c. It resolves the same
   Semi resource keys the stock slider template uses (`SliderTrackBackground`, `SliderTrackForeground`,
   `SliderThumbBackground`, `SliderThumbWidth`, …), so it should track the theme and match the volume
   slider beside it — but this is the one change that needs an eyeball.
3. **P3 found a second bug**: `OnSpectrumLevelChanged` read `DateTime.UtcNow` directly rather than the
   injected clock, so the first delta-invariance tests passed *vacuously* (nothing was decaying at all
   under a test clock). Unified onto one clock, after which the tests went properly red.
4. **A stall clamp was added** (`MaxFrameDelta`, 100 ms) that the plan did not anticipate. A frame gap of
   seconds means the window was occluded, not that seconds of animation are owed; without the clamp the
   bars snap to silence in one jump on restore. Covered by its own test.
5. **One extra fix, outside the plan**: `PlaybackProgressTracker.UpdateTrackPlayedDuration` reformatted
   both time labels and raised `TimeLabelsChanged` on *every* position update — during a crossfade, 120
   string allocations and 120 notifications a second to produce identical text. Now it compares whole
   seconds and only notifies when the label actually changes.
6. **The transport's `ResilientTicker` fix was superseded.** It was applied first (red-first) and then
   removed with the timer it guarded; the same fault-guard contract now lives in `FrameTicker` and is
   covered by `FrameTickerTests`.

### Remaining

- **Run the app and look at it.** Specifically: the new position bar against the old slider (P2), the
  transport meter at 56 bars instead of 160 (P5c), and the meter's fade in/out (P6).
- Capture before/after `--renderdiag` numbers under load, which is the acceptance evidence this plan asks
  for and the only thing that proves the stutter is actually gone.


## Diagnosis

Four independent causes, all confirmed in the current code.

**1. Timer/vsync aliasing.** `PlayerTransportViewModel.cs:471-476` runs a raw
`Observable.Interval(16.67ms)` on the Rx threadpool scheduler, `.ObserveOn(AvaloniaScheduler.Instance)`,
so every tick is a dispatcher post. The clock has no relationship to the compositor's frame clock: even
idle, some frames get two updates and some none. `PlaybackProgressTracker` is time-anchored
(`position = anchor + elapsed × rate`), so the *value* is always right — only the *moment it reaches the
screen* is irregular. Under load the threadpool timer fires late and the queue backs up, and the drift
becomes visible steps.

**2. Every tick costs a layout pass.** Avalonia 12's `Track` declares
`AffectsArrange<Track>(… ValueProperty …)`. Writing `Slider.Value` therefore invalidates *arrange*, not
just render — 60 measure/arrange passes a second over the slider subtree for a bar moving a fraction of
a pixel.

**3. Dispatcher contention — the bar is not alone on the UI thread.** The GStreamer `spectrum` element
posts every 16 ms (`Aurena.Audio/GStreamer/GStreamerPcmBridge.cs:699`, interval `16_000_000` ns ≈ 62/s).
Each message is regex-parsed and published (`GStreamerSpectrumProcessor.cs:20`);
`VuMeterViewModel.OnSpectrumLevelChanged` (`VuMeterViewModel.cs:97`) marshals to the UI thread and writes
10–20 reactive properties, each firing a per-band `WhenAnyValue` subscription that calls
`InvalidateVisual()` (`VuBarsControl.cs:275-296`). Add the 33 ms decay ticker
(`VuMeterViewModel.cs:71`) and the 60 fps position tick and the UI thread is fielding roughly 150
unsynchronised posts a second.

**4. Per-frame render cost of the neighbour.** `VuBarsControl.Render` expands 10 bands to 160 bars:
two `float[160]` allocations per frame (`ResampleLevels`), a fresh `LinearGradientBrush` + gradient stops
+ `Typeface` per frame, then 160–480 gradient-filled rectangles. In the transport it sits at
`Opacity="0.1"` behind everything (`PlayerTransportView.axaml:98-106`), nested with a second bound
opacity on `VuBarsControl` itself (`VuMeterView.axaml:21`) — each non-unity opacity a candidate composite
layer. Nearly-invisible decoration consuming the frame budget the bar needs.

**Not a cause: hardware acceleration.** Skia on Metal is already in use on macOS. `Program.cs:291-321`
configures only X11 (`Glx → Egl → Software`) and never logs which mode won, so a silent Software fallback
on X11 is possible and worth logging — but the stutter under investigation is UI-thread scheduling and
layout, not fill rate. The relevant hardware lever is that Avalonia's **compositor runs on its own render
thread**, which is what this plan reaches for.

## Design decisions

1. **Frame clock, not wall clock.** `TopLevel.RequestAnimationFrame(Action<TimeSpan>)` exists in
   Avalonia 12.0.5 and is single-shot — the callback re-requests for the next frame. One update per
   *rendered* frame, self-throttling, no backlog. `PlaybackProgressTracker` is already time-anchored, so
   it is indifferent to tick spacing; this is a pure edge change, no maths touched.

2. **Per-second rates, not per-tick constants.** This is the trap in the VU port.
   `VuMeterViewModel.cs:20-26` holds `DecayPerTick = 0.025f`, `PeakFallPerTick = 0.014f`,
   `FadeOutPerTick = 0.04`, `FadeInPerTick = 0.10` — all calibrated to a *fixed* 33 ms tick. Under a
   frame clock the interval becomes the refresh rate **and becomes variable**: ~2× too fast on 60 Hz,
   ~4× on 120 Hz, and — perversely — *slower* exactly when the machine is struggling and dropping frames.
   Every `PerTick` constant must become a per-second rate multiplied by the real frame delta, exactly as
   `PlaybackProgressTracker` already does. `PeakHoldDuration` and `SignalTimeoutSeconds` are already
   wall-clock (`now - _peakSetTimes[i]`) and do not move — the code is half-converted already.

3. **The push feed becomes a latest-wins store; the frame clock is the only render trigger.** RAF cannot
   drive a push feed — spectrum messages arrive when GStreamer says so. What changes is that
   `OnSpectrumLevelChanged` stops being a *render trigger* and becomes a store of the newest levels. Two
   messages landing between frames means the newest is drawn and the other skipped, which for a meter is
   exactly right; today both are processed in full and both invalidate.

4. **Keep the UI thread as the single serialisation domain.** The tempting optimisation — write levels
   into a lock-free buffer straight off the bus lane and read it from the RAF callback — is a cross-thread
   read of subscriber state and violates both `docs/ui-threading.md` (enforced by
   `UiThreadMarshallingAnalyzer`) and the bus-lane ownership rule in `CLAUDE.md`. The handler keeps its
   `OnUi` marshalling; what it *does* inside shrinks to a plain field write. The dispatcher post count is
   unchanged, but each post becomes trivial instead of 10–20 property raises plus up to 20 invalidations.

5. **The progress bar leaves the `Slider` arrange path.** Even at one update per frame, `AffectsArrange`
   on `Track.ValueProperty` is the expensive half. The fill is drawn directly (a `Render` override, or a
   `Border` moved by `RenderTransform` — render-only, no layout). The `Slider` may remain for hit-testing
   and the scrub thumb; only the fill stops going through arrange.

6. **The VU meter needs no equivalent.** `VuBarsControl` is already a custom `Render` override — render
   only, no layout per update. Its ceiling is per-frame *drawing* cost, so the caching work in Phase 5
   matters more there than it would for the bar.

7. **Advance the simulation globally, invalidate per control.** `VuMeterViewModel` is a single DI
   instance (`Aurena.UI/Editors/ServiceCollectionExtensions.cs:31`) injected into *both*
   `PlayerTransportViewModel` and `AudioProcessingEditorViewModel`, so two `VuBarsControl`s can be on
   screen at once (transport `Opacity="0.1"`, equaliser settings `Opacity="0.2"`). `RequestAnimationFrame`
   is a `TopLevel` API and therefore lives on the *control*. So the VM exposes an `Advance(TimeSpan now)`
   that is idempotent for a given frame timestamp, and each attached control's RAF callback calls it and
   then invalidates itself — otherwise two attached controls double-decay the shared state. The progress
   bar has no equivalent problem: one VM, one control.

8. **Opacity goes fully declarative.** Unlike bar levels, the meter's fade *is* a known 0→1 ease over a
   fixed duration — a plain Avalonia `Animation`, run on the compositor, no tick involvement at all. This
   also deletes the failure mode the defensive comment at `VuMeterViewModel.cs:130-135` was written for:
   if the tick dies, opacity can no longer be pinned wherever it last sat.

## Phases

Each phase is its own commit. P1 and P2 fix the reported symptom and are independently shippable;
P3–P7 remove the load that makes the symptom appear in the first place. P5 and P7 are pure wins that need
nothing else to land first, so they are the safest place to start if P1 needs discussion.

### P0 — Baseline (no behaviour change)

- Enable `TopLevel.RendererDiagnostics.DebugOverlays` (`RendererDebugOverlays.Fps | DirtyRects |
  LayoutTimeGraph | RenderTimeGraph`) behind an existing debug/CLI switch, so "is this layout or render?"
  is answerable rather than assumed.
- Log the resolved X11 rendering mode in `Program.cs:314-321` so a silent Software fallback is visible.
- Capture before/after numbers under a synthetic load. **Do not skip** — every later phase's claim is
  measured against this.

### P1 — Progress bar onto the frame clock

- Replace the `ResilientTicker` interval in `PlayerTransportViewModel.StartSmoothUpdates` with a
  self-rescheduling `TopLevel.RequestAnimationFrame` callback that calls the existing
  `_progress.Tick(isPlaying, engineIsSeeking)`. Keep the guard: a RAF callback that throws must also
  re-request, or the bar stops just as permanently as the unguarded interval did.
- The RAF lives at the view edge (the `TopLevel` is a view concern); the VM keeps ownership of *what*
  a tick does. `PlaybackProgressTracker` is untouched.
- Start/stop semantics stay as `StartSmoothUpdates` / `StopSmoothUpdates`; RAF additionally stops for
  free when the window is minimised or occluded.
- **Already done (2026-08-31), ahead of the rest of this phase:** that interval was a raw
  `Observable.Interval` — precisely the shape `ResilientTicker` was written to replace
  (`Aurena.UI/Threading/ResilientTicker.cs:18-30`). One throw out of `Tick` killed smooth progress for the
  whole session, silently; the VU meter was guarded, the transport was not. Now `ResilientTicker.Start`,
  guarded red-first by `Aurena.Tests/UI/PlayerTransportTickResilienceTests.cs`. Two incidental changes came
  with it: the tick scheduler is injectable (`IScheduler? tickScheduler = null`, matching
  `VuMeterViewModel`) so the fault is testable on a virtual clock, and the redundant
  `.ObserveOn(AvaloniaScheduler.Instance)` is gone — the interval is now scheduled *on* the Avalonia
  dispatcher rather than timed on the threadpool and hopped across, removing a thread transition per tick
  and matching what the VU meter already did. Note this is only a *robustness* fix: it does nothing for
  the stutter, which is what the rest of P1 addresses.

### P1a — Interim: prioritise the bar over the meter (optional, revert after P4)

If P1 cannot land immediately, the cheapest partial mitigation is to stop a spectrum burst delaying the
position update. `ViewModelBase.cs:60-62` already exposes an `OnUi(action, DispatcherPriority)` overload,
so the VU meter's marshalled writes can be posted below the transport's. This addresses contention
(cause 3) only — it does nothing for the timer/vsync aliasing that is the primary cause, and it buys
nothing once P1 and P4 land. Treat it as a stopgap and revert it: two different dispatcher priorities for
UI writes is a subtlety with no owner once the real fix is in.

### P2 — Progress fill off the arrange path

**Why it is a separate phase.** P1 caps *how often* the bar updates; it does not make an update cheaper.
`AffectsArrange<Track>(… ValueProperty …)` means every `Slider.Value` write still drags the slider
subtree through measure/arrange before anything can be drawn. This phase removes the cost itself, so a
frame that does update costs a repaint and nothing more.

**The crux:** the fill can leave the arrange path easily; the *thumb* is the question. If the thumb must
track playback continuously, `Value` still has to be written every frame and the arrange cost comes back
with it. Three resolutions, in order of preference:

**2a. Purpose-built control (recommended).** One control rendering track, fill and thumb in a single
`Render` override, with a `double Fraction` styled property registered via `AffectsRender` (never
`AffectsArrange`), plus pointer handlers for scrub. No template, no layout work, and it drops the Semi
`Slider` template chrome the transport does not use. Largest diff, cleanest result, and it makes the
declarative-animation variant of decision 1 straightforward later (animate `Fraction` on the compositor
and the UI thread does ~1 unit of work per second).

**2b. Keep the `Slider`, draw the fill beside it.** The `Slider` becomes the scrub/hit-test surface only
and its `Value` is written just on seek — a handful of times a minute instead of 60 times a second —
while a sibling control in the same `Grid` cell draws the fill from an `AffectsRender` property. This
only works if the thumb does not need to track playback: either hide it during playback and reveal it on
pointer-over (common in media players, and a deliberate look change to agree first) or move it separately
by transform. Smaller diff than 2a, but the thumb decision is a UX call, not a technical one.

**2c. `RenderTransform` on the existing fill.** Smallest possible diff: keep the XAML structure, stretch
the fill `Border` to full width and set `RenderTransform` to a `ScaleTransform` with `ScaleX = fraction`
and `RenderTransformOrigin` at the left edge. Transform changes do not invalidate layout — they are
applied at composition — so the arrange cost goes without a new control. Caveat: scaling a `Border`
scales its corner radii and border thickness with it, which is fine for a plain rectangular fill and
visibly wrong for a rounded-end one. Check the current Semi slider appearance before choosing this.

**Unaffected either way:** the `Classes.seeking` opacity pulse (`PlayerTransportView.axaml`) is already a
compositor-side style animation and needs no changes.

**Acceptance:** P0's `LayoutTimeGraph` for the transport subtree should flatten to idle during playback.
If it does not, the fill is not actually off the arrange path.

### P3 — VU decay becomes time-based (red first)

Per `CLAUDE.md`, the test is written red before the fix.

- Red test: advancing the decay simulation by 100 ms in one step and in ten steps must produce the same
  level. This **fails** today because decay is per-tick, and it is the exact regression a frame-clock
  port would otherwise introduce silently.
- Convert `DecayPerTick` / `PeakFallPerTick` / `FadeInPerTick` / `FadeOutPerTick` to per-second rates
  applied against a delta. The comments at `VuMeterViewModel.cs:20-26` already record the intended
  per-second figures (`~0.75/s`, `~0.42/s`, `~0.8 s fade`, `~0.3 s fade`), so the calibration is not
  guesswork.
- Introduce `Advance(TimeSpan now)` (decision 7): idempotent per frame timestamp, replacing `TickDecay`.
- Still driven by the existing 33 ms `ResilientTicker` at this point — behaviour-preserving, so the phase
  is verifiable on its own.

### P4 — VU render driven by the frame clock

- `VuBarsControl` requests animation frames; each callback calls `Advance(now)` then `InvalidateVisual()`
  once.
- Delete the per-band `WhenAnyValue(...).Subscribe(_ => InvalidateVisual())` block
  (`VuBarsControl.cs:275-296`) and the `_bandSubscriptions` machinery it needs.
- `OnSpectrumLevelChanged` keeps its `OnUi` marshalling (decision 4) but only stores levels.
- Retire the 33 ms `ResilientTicker` for the meter.
- **Deletion, per change hygiene:** with nothing subscribing to them, `VuBandViewModel.Level` /
  `PeakLevel` no longer need `RaiseAndSetIfChanged` — nothing binds them, only the control reads them.
  `VuBandViewModel` can collapse toward a plain `float[]` plus the frequency labels, removing the
  ReactiveUI plumbing and ~20 property-change notifications per spectrum message. Check
  `Aurena.Tests/UI/VuMeterViewModelTests.cs` for reads of these before collapsing.

### P5 — VU per-frame render cost

`VuBarsControl.Render` rebuilds its entire drawing apparatus from scratch on every frame. Four cuts,
in rough order of payoff. All four are independent of P4 and can land before it — they reduce the cost
*per* frame whatever drives the frames — but they are worth re-measuring after P4, which changes how
many frames there are.

**5a. Cache the brushes and typeface.** `VuBarsControl.cs:143-165` resolves `SemiColorPrimary`, builds a
`LinearGradientBrush` with three `GradientStop`s, resolves two further brushes and constructs a
`Typeface` on *every* `Render`. At 60 fps with two meters attached that is several hundred short-lived
objects a second, none of which differ between frames. Hold them as fields and rebuild only on
`ActualThemeVariant` change and on the `AffectsRender` properties already declared at
`VuBarsControl.cs:57-61`. Note the gradient uses `RelativeUnit.Relative`, so a single brush instance is
correct for all bars — it does not need to be per-bar, and caching it changes nothing visually.

**5b. Reuse the resample buffers.** `ResampleLevels` (`VuBarsControl.cs:242+`) allocates a fresh
`float[targetCount]` twice per render. At 160 bars, 60 fps, two attached controls that is on the order of
38 000 floats a second going straight to Gen0 — GC pressure landing on the exact thread whose latency
this whole plan is about. Two instance-field buffers, resized only when the bar count changes; the method
is already pure, so it becomes fill-into-buffer rather than return-new.

**5c. Reconsider 160 bars from 10 bands.** `PlayerTransportView.axaml:99` sets `BarCount="160"` against a
10-band source (`FrequencyLabels`, `VuMeterViewModel.cs:29-30`), so `ResampleLevels` linearly
interpolates 150 bars of invented detail, and `Render` then draws each as its own gradient-filled
rectangle plus a peak marker — up to ~480 draw calls per frame, at 10% opacity, behind other content.
40–60 bars should be indistinguishable there and cuts draw calls roughly threefold. Eyeball before
committing to a number (open question 2). The equaliser-settings instance uses the default count and is a
separate judgement — it is larger, at 20% opacity, and actually looked at.

**5d. Collapse the nested opacity.** The transport nests `VuMeterView Opacity="0.1"`
(`PlayerTransportView.axaml:104`) over `VuBarsControl Opacity="{CompiledBinding Opacity}"`
(`VuMeterView.axaml:21`). Each non-unity opacity over non-trivial content is a candidate offscreen
composite layer, and two nested is two layers per frame. Fold the constant 0.1 into the VM's opacity
target (or into the cached brush alphas from 5a) so exactly one opacity applies. Do this *with* 5a, since
baking alpha into cached brushes is only sane once the brushes are cached.

### P6 — Meter opacity to a declarative animation

- Move the fade off the tick entirely onto an Avalonia `Animation` on a styled property, per decision 8
  and the `AnimatedHeightContentControl.cs:305-335` pattern already in the codebase.
- Delete `FadeInPerTick` / `FadeOutPerTick` / `_targetOpacity` and the defensive snap-to-full at
  `VuMeterViewModel.cs:136-139`, whose failure mode no longer exists.

### P7 — Stop paying for an invisible meter

- The `spectrum` element's 16 ms interval (`GStreamerPcmBridge.cs:699`) is twice the rate the 33 ms decay
  could ever show; ~33 ms halves the message count with no visible difference. Cheap, independent win —
  can land before P4 if desired.
- Investigate whether the `spectrum` element is torn down when no meter is on screen. If it is not, that
  is ~62 regex parses and bus publishes per second of pure waste whenever the transport is hidden by a
  take-over shell or the equaliser editor is closed. RAF stopping when nothing renders removes the
  *drawing* cost automatically; this removes the *producing* cost.

## Testing

- `PlaybackProgressTracker` already takes an injectable `Func<DateTime>` clock and is fully covered by
  `Aurena.Tests/UI/PlaybackProgressTrackerTests.cs` — P1 changes only who calls `Tick`, so those tests
  must continue to pass untouched. If P1 requires editing them, the edge/maths separation has been broken.
- P3's red-first test (delta-invariance of decay) is the guard that keeps the frame-clock port honest for
  future changes, AI-authored or otherwise.
- `Aurena.Tests/UI/ResilientTickerTests.cs` and `VuMeterViewModelTests.cs` bound the existing behaviour;
  check both before deleting the meter's ticker in P4.
- Frame-clock behaviour itself is not unit-testable — P0's overlays plus a manual before/after under
  synthetic load are the acceptance evidence, and should be recorded in the commit message.

## Risks

- **Silent decay-rate regression** if P4 lands before P3. Enforced by phase order and by P3's test.
- **Double-advance** of the shared VU state with two meters visible (transport + equaliser settings open
  at once). Decision 7's idempotent `Advance` is the guard; test it explicitly with two callers in one
  frame.
- **RAF starvation** — if the compositor is not rendering, the progress bar stops advancing. This is the
  intended behaviour when nothing is visible, but confirm the bar re-anchors correctly on restore rather
  than jumping: `OnPlayStateChanged` already re-anchors, and the tracker is time-anchored, so a restore
  should land at the correct position rather than replaying missed frames.
- **P2 scope creep** into a full custom transport control. The fill is the only thing that needs to leave
  the arrange path.

## Open questions

1. Does P2 keep the `Slider` (thumb + hit-testing, fill drawn separately) or replace it outright? Prefer
   keeping it — smaller change, no scrub regression risk.
2. Is 40–60 bars visually acceptable in the transport, or is the 160-bar texture load-bearing at 10%
   opacity? Eyeball before committing.
3. Should P7's spectrum teardown be reference-counted by visible meters, or is the interval reduction
   enough on its own?

## References

- `AnimatedHeightContentControl.cs:36-40` — the existing frame-clock-over-timer decision and rationale.
- `docs/ui-threading.md` — marshalling rules that decision 4 preserves.
- `docs/message-bus.md` — bus-lane ownership, the other half of decision 4.
- `CLAUDE.md` — change hygiene (P4's deletions) and red-first bug-fix rule (P3).
