# VU analyser — replace the spectrum element with a pad probe

Move the thing that produces the VU meter's band levels from a GStreamer
element *in* the chain to a read-only **pad probe** beside it, with the band
analysis done in managed code.

Status: **built, 2026-09-19**, on `feature/bit-perfect-output` as the commit
after bit-perfect output. What was measured rather than assumed is recorded in
§7; the rest of this document is the design as it was agreed, and the code
followed it.

## 1. Why

Bit-perfect output links the appsrc straight to the sink so that nothing in the
chain can write a sample. The `spectrum` element is the one exception it makes,
because the element only *reads*: it declares identical caps on both pads, works
in place without writing, and hands the buffer on as it found it
(`GStreamerPcmBridgeBitPerfectTests.The_vu_tap_reads_the_samples_without_touching_them`
holds it to that, byte for byte).

Being in the chain still costs something, though, because an element has to
negotiate caps. From `gst-inspect-1.0 spectrum`:

```
format: { S16LE, S24LE, S32LE, F32LE, F64LE }
  rate: [ 1, 2147483647 ]
channels: [ 1, 2147483647 ]
```

`S24_32LE` — 24 bits carried in four bytes, which is what a FLAC decoder emits
for a 24-bit file — is **not** in that list. Its absence is an omission rather
than a limitation (the element handles 24-bit *packed*, which is the harder of
the two to read), but negotiation does not care. In the ordinary chain an
`audioconvert` bridges the gap silently. In a bit-perfect chain there is nothing
to bridge it with, and nothing being there is the point — so today
`PcmChainPlan.CanTap` leaves the tap out and the meter sits still for 24-bit
FLAC.

A probe has no such problem: it is not an element, takes no part in negotiation,
and cannot alter the stream by construction.

Three other things fall out of the move:

- **One implementation, both modes.** The alternative — keep the element for the
  ordinary path, probe only in bit-perfect — means two analysers that must agree
  on their magnitudes, or the bars visibly change character when the mode is
  toggled. Two sources of truth for one readout is the worse outcome.
- **One fewer element in everybody's pipeline**, bit-perfect or not.
- **It removes the unreclaimed element per format change.** The bridge removes
  and forgets an element that leaves the chain (see the note on `_stages` in
  `GStreamerPcmBridge`); with tap membership following the sample width, a mixed
  16/24-bit library currently leaves one spectrum element behind per crossing.
  Nothing joins or leaves once the tap is a probe.

## 2. Placement — one positional rule, not a per-mode switch

> The analyser observes **the last pad before the volume element, or the appsrc's
> src pad when the chain has no volume element.**

This reproduces today's behaviour exactly rather than quietly relocating the
meter while ostensibly fixing a format problem.

- **Ordinary chain** — that pad is downstream of the equaliser and upstream of
  the fader. The bars respond to the EQ curve (conventional: a spectrum display
  shows what is being sent, and a curve you can see working is easier to trust
  than one you can only hear) and do not track the volume slider (also
  conventional: pre-fader metering, so the meter describes the signal and not the
  monitoring level — and the bars keep moving while muted).
- **Bit-perfect chain** — there is no equaliser and no fader, so that pad *is*
  the appsrc's. The bars show the file as it goes to the DAC. The reading differs
  because the chain differs, not because the rule did.

Stated positionally rather than per-mode deliberately: a per-mode rule is two
special cases that can drift, and a positional one keeps the meter correctly
placed through any future change to what the chain contains.

## 3. The analysis

`spectrum` currently posts magnitudes that `GStreamerSpectrumProcessor` maps to
the 10 band levels the meter renders — dB against a −80 threshold, mapped to
0–1. Whatever replaces it must land on the same scale, or the bars shift under
existing users.

### 3.1 The exact contract to match

Measured on this machine, 2026-09-19. The replacement has to reproduce all of
it, because the meter and its tests are calibrated against it:

| Fact | Value | Where |
| --- | --- | --- |
| Bands | 10 | `GStreamerPcmBridge.BuildSpectrum` |
| Threshold | −80 dB | same |
| Posting interval | 33 ms (~30 Hz) | same |
| `message-magnitude` | true; phase off | same |
| `multi-channel` | **false** (element default) — one result averaged across channels, not one per channel | element default |
| dB → level | `clamp((db + 80) / 80, 0, 1)` | `GStreamerSpectrumProcessor.Process` |

**The band edges are linear, not logarithmic, and they move with the sample
rate.** `BuildSpectrum` tries to set `frequency-scale` inside a `try/catch`
marked "older GStreamer" — and on this build the property **does not exist**, so
that set silently does nothing and the element uses its linear default. With
`bands=10` that means each band spans `rate / 2 / 10`: 0–2205 Hz, 2205–4410 Hz …
at 44.1 kHz, and twice as wide at 96 kHz.

That is almost certainly not what anyone would design — a music meter wants
logarithmic bands — but it **is** what the bars currently show, and changing it
is a visible change to every user's meter. Treat it as a separate, deliberate
decision, not something to quietly fix while porting. If it is changed, the
scale-continuity comparison in §4 will disagree loudly and correctly; decide
which of the two you want *before* running it, so the comparison is a check and
not a surprise.

### 3.2 Choosing the maths

Open choice, to be settled by measurement rather than by argument:

- **FFT + band mapping.** Closest to what is being replaced; more code.
- **A bank of IIR band-pass filters**, one per band, tracking RMS. Cheaper per
  sample, no windowing artefacts, and arguably more VU-like in its behaviour.

Either way it must read **every format the bus can carry** — S16LE, S24LE,
S24_32LE, S32LE, F32LE, F64LE — at any channel count, which is the whole point of
the exercise. `PcmSampleFormatExtensions` already names them; the decode to float
for analysis is per-format and small.

**Cost is worth measuring, not assuming.** `spectrum` does its FFT in C. Ten
bands at ~30 Hz on stereo 44.1 kHz is nothing on a desktop; on a Pi-class kiosk
sharing a core with decode, the equaliser and the UI it is worth a number. Decimate
before analysing if it helps — the top band is well below Nyquist.

**Threading.** The probe fires on the GStreamer streaming thread, and that thread
must not be made to wait. Copy out and analyse off it, or analyse cheaply in
place — but never publish to the bus from inside the probe callback without
thinking about where the handler will run (`AURBUS002`; see `docs/message-bus.md`).
The existing processor publishes `SpectrumLevelChangedEvent`, and the meter's
subscribers are already `SubscribeOnUi`.

## 3.3 Two mechanical traps

- **The probe has to move when the chain does.** `RelinkChain` tears the run
  apart and rebuilds it, so a probe left on a pad whose element has been removed
  and forgotten is attached to nothing — or worse, to something freed. Attach and
  detach inside `RelinkChain` alongside the linking, under the same positional
  rule, and remove the probe *before* the elements leave the bin. `ByteCapture`
  in `GStreamerPcmBridgeBitPerfectTests` shows the attach/remove shape, including
  holding the `PadProbeCallback` in a field so the GC cannot collect the native
  callback.
- **Tests skip silently without the runtime.** The real-pipeline tests guard on
  `GStreamerAvailable()` and return early, so on this Mac they report green in
  under a millisecond having asserted nothing unless
  `DYLD_FALLBACK_LIBRARY_PATH=/opt/homebrew/lib` is set. Every claim in §4 is
  worthless without it. Mutation-test at least one new assertion — break it on
  purpose and watch it go red — before believing a green run.

## 4. Acceptance criteria

The safety net is already written, which is unusual for a refactor of this kind.
Both of these must pass **unchanged** — they were written after a regression that
put the fader on the wrong side of the tap:

- `GStreamerPcmBridgeVolumeTapTests.Pulling_the_fader_down_leaves_the_spectrum_levels_alone`
- `GStreamerPcmBridgeVolumeTapTests.Muting_still_silences_what_reaches_the_sink`

If a probe-based analyser moves the meter's character or its position, those go
red before a user notices.

New, and red-first:

- **Levels for a format the element could never read.** Push `S24_32LE` through a
  bit-perfect bridge and assert band levels arrive. Fails today by construction —
  this is the feature.
- **Byte identity is retained.** Extend the bit-perfect byte-comparison tests to
  the probe: bytes out equal bytes in, for every format, with the analyser
  running. A probe cannot write, but the test is what says so.
- **Scale continuity.** Run the same tone through the old element and the new
  analyser and compare the ten band outputs. Do this **before** deleting the
  element — it is the only moment both exist to be compared.

## 5. Sequencing

1. Analyser in managed code, pure and format-agnostic, with unit tests against
   synthesised tones. No pipeline involvement — it is a function from PCM and a
   `PcmFormat` to ten levels.
2. Scale-continuity comparison against the live `spectrum` element. Settle FFT vs
   filter bank here, on measurements.
3. Attach as a pad probe under the positional rule; publish
   `SpectrumLevelChangedEvent` from it.
4. Delete the `spectrum` element, `PcmStage.Spectrum`, `PcmChainPlan.CanTap` and
   the `_hasSpectrum` probe with it — including the two chain-plan tests that
   only describe the old constraint. The mode's chain becomes unconditionally
   empty, which simplifies `PcmChainPlan.Between` back to a single question.
5. Drop the "no VU tap for this format" wording from the bridge's chain log, and
   the interim tooltip line if it has been added by then.

## 6. What this does not change

- The meter's appearance, its scale, and its position in both modes.
- Bit-perfect's guarantee. The tap could not write before and cannot write now;
  what changes is that it can read everything.
- The equaliser's effect on the bars, which is preserved by §2 and is the
  conventional behaviour.

## 7. As built

- **FFT, not a filter bank** (§3.2, settled on measurement). The transform the
  element uses for ten bands is 18 points long, so a direct evaluation of the
  ten bins costs ~180 multiply-adds per transform and needs no FFT library at a
  length no power-of-two FFT would take anyway. Measured cost: **0.33 % of real
  time** for stereo 44.1 kHz (60 s of audio analysed in 198 ms, Release, M-series
  Mac). No decimation needed.
- **The scale matches the element to within 0.001 of a band level** (0.08 dB)
  across all ten bands — `SpectrumBandAnalyserScaleTests`, which runs both and
  compares, and is kept rather than deleted with the element: the element still
  exists in every GStreamer install, so the calibration stays checkable.
- **One thing the port got wrong first, and the comparison caught**: gstfft's
  Hamming window divides by `len`, not the textbook `len − 1`. At an 18-point
  window that is not a rounding difference — it moved the two leakage-dominated
  end bands by 5 dB while leaving the middle eight looking perfect. A port that
  had only been eyeballed against a tone would have shipped it.
- **`ImmutableArray<T>` compares by backing-array reference**, so an
  `Assert.Equal` of two of them is an identity test rather than an element-wise
  one. It fails on equal content and reports "Collections differ" with two
  identical-looking arrays. Compare `float[]`.
- The band edges were left **linear and rate-following**, as §3.1 requires:
  this change moved the analysis, not the meter. Making them logarithmic is
  still an open decision, and the scale comparison above is what will disagree
  when someone takes it.
- **Every GLib wrapper the probe touches is disposed**, and it is not hygiene.
  `info.Buffer`, `info.Event`, `ParseCaps()` and `pad.CurrentCaps` each hand
  back a wrapper holding a reference; one merely dropped is cleaned up by
  `~MiniObject`, which does not unref on the finalizer thread but schedules a
  50 ms `Timeout.Add` on the GLib main loop. At ~200 buffers a second that is a
  flood of sources landing on the thread the pipeline's bus is dispatched on.
  The same `using` was added to the two test probes.
- **A pre-existing flake worth knowing about before it is blamed on this.** The
  real-GStreamer tests abort the test host roughly one run in seven, with
  `NullReferenceException at GLib.Signal.ClosureDisposedCB` — a race in
  GLibSharp's signal-closure teardown, unrelated to the meter. Measured on
  matched alternating runs: **2 aborts in 14 at `7425e243` (before this work)
  and 2 in 14 after it**. It is a bug in the binding, not in Aurena, and it is
  still open.
- **The two acceptance tests in §4 kept their assertions and lost their sink.**
  They ran against the platform's own output, so every run of the suite played
  a 1 kHz tone out of the speakers — which is how a suite teaches people not to
  run it. They now use a `fakesink` with `sync` left **on** (they measure over
  wall-clock windows while moving the fader between them, so the stream still
  has to advance at the rate the clock does). Neither half ever needed the
  audio to be audible: one reads the published levels, the other a probe on the
  sink's own pad. Both were re-mutation-tested afterwards — tap below the fader
  reddens the first, a fader that stops muting reddens the second — because a
  test that silently takes its "no dataflow" escape hatch looks exactly like a
  test that passed.

## 8. Note for whoever next touches the UI fades

The transport strip and the audio-processing editors now fade rather than
snapping, via `Reveal` (show/hide) and one app-wide opacity transition
(enable/disable). Three attempts at that shipped looking fine and animating
not at all, so the fourth came with a harness: **`Aurena.UI.Tests`**, headless
Avalonia over the real style sheet. What it caught, and what it costs:

- **Avalonia `Transition`s tick under the headless platform; explicit
  `Animation.RunAsync` does not** (measured — an animation left its target
  untouched over 400 ms of ticking while a transition interpolated normally).
  Anything asserted about an animation there has to be transition-driven.
- **Transitions advance on the wall clock, not per frame.** 320 forced frame
  ticks moved a 180 ms fade by 0.003. The harness sleeps real time and pumps
  frames alongside it.
- **The bug none of the reasoning found**: an attached `bool` property
  defaulting to `true` is not "changed" when a binding first assigns `true`, so
  the handler never ran and the first *hide* was mistaken for the initial
  application and snapped. Every row bound to something that starts true did
  this. The property is `bool?` now, starting null, so the first value is always
  a change.
