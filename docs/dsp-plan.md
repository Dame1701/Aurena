# DSP / audio-effects plan

Aurena is a GStreamer-based music player. This plan captures which DSP features are worth
building, in what order, and how each maps onto the GStreamer pipeline — using Roon's DSP
engine as the benchmark to match or exceed.

## Background: what GStreamer gives us

GStreamer has solid DSP support, both built-in and via plugin bridges:

- **`audiofx` family** (gst-plugins-good/bad): `equalizer-nbands` / `equalizer-10bands`
  (peaking-only graphic EQ), `audiodynamic` (compressor/expander), Chebyshev & windowed-sinc
  band filters (`audiocheblimit`, `audiowsinclimit`, …), `audioecho`, `audioamplify`,
  `audiopanorama`, `audiokaraoke`, `audiodelay`, `scaletempo`, `pitch` (soundtouch),
  `webrtcdsp` (AEC/NS/AGC), plus `spectrum` / `level` for analysis.
- **Plugin bridges**: `ladspa` and `lv2` expose the entire LADSPA/LV2 ecosystem as GStreamer
  elements — parametric EQs, convolvers, reverbs, etc.
- **Custom DSP**: subclass `GstAudioFilter` / `GstBaseTransform`, or process raw PCM inline via
  `appsink`/`appsrc` — the pattern already used for the loudness analyser (`appsrc→rganalysis`).

DSP sits in the pipeline pre-output. We already have an `IPcmBridge` with a `LoudnessGain`
stage applied pre-EQ, so raw PCM is already ours to process at that point.

## Benchmark: Roon's DSP engine

Roon ships: Parametric EQ, Procedural EQ (ordered effect chain), Headroom Management,
Sample-Rate Conversion (incl. DSD upsampling), Speaker Setup (per-channel delay / distance /
level), Crossfeed, Convolution (import impulse responses for room/headphone correction), and
Volume Levelling (R128/ReplayGain).

**We already ship Volume Levelling** — the loudness/ReplayGain work with `LoudnessGain` feeding
the PCM bridge. One box already ticked.

## Build order

### Tier 1 — do first (best value:effort; the controls users touch daily)

1. **Real parametric EQ.** Stock `equalizer-nbands` is peaking-only and crude. To match Roon,
   build a biquad chain with proper filter *types* — peak, low/high shelf, low/high pass, notch,
   all-pass — with per-band Q and gain. Either chain biquads in the PCM bridge (we own raw PCM
   there) or host an LV2 parametric EQ. Ship with presets. Existing pre-EQ plumbing already points
   here.
2. **Crossfeed for headphones.** Cheap (`libbs2b` / bs2b algorithm), disproportionately loved for
   reducing hard-panned-stereo fatigue on older recordings. Roon has it; most players don't.
3. **Headroom management.** Pairs with EQ — a +6 dB boost clips. Auto-detect the max positive gain
   in the EQ chain and apply matching pre-attenuation. Trivial maths, prevents a whole class of
   distortion complaints.

Ship Tier 1 as **one coherent "DSP" feature** — the three share a UI surface and a pipeline
insertion point.

### Tier 2 — the audiophile magnet

4. **Convolution engine.** Roon's headline feature: import a WAV impulse response for room
   correction (REW/Dirac) or headphone correction. No great built-in convolver in GStreamer, but
   `IR.lv2` (zita-convolver, partitioned convolution) does it well. This is what makes serious
   listeners take the player seriously.
5. **Expose high-quality resampling.** `audioresample` already has a `quality` property (0–10,
   sinc-based). Surface it, default high, document it. Skip DSD upsampling unless a specific user
   pulls for it — niche and painful.

### Tier 3 — only for multichannel / active-speaker users

6. **Speaker setup**: per-channel delay (distance comp), channel level trim, crossover filters for
   active/bi-amped speakers. Real work, narrow audience.

## Where we can exceed Roon

- **One-click AutoEQ.** Roon makes you hunt down and import correction filters. Aurena could let a
  user pick their headphone model and auto-apply a correction curve from the AutoEQ database —
  turning Tier-1 EQ + Tier-2 convolution into a zero-effort "your headphones are now flat" button.
  Genuinely better UX than Roon.
- **Equal-loudness (Fletcher–Munson) compensation.** Auto-adjust tonal balance at low volume so
  bass/treble don't vanish (ISO 226 contour tracking the volume fader). Roon doesn't really do this;
  a standout "smart" feature.
- **Device-following DSP profiles.** Output is already device-aware — auto-swap the whole DSP chain
  when moving speakers→headphones (crossfeed + correction on, room-correction off). Roon does this
  per-zone; seamless per-device feels magic.

## Recommended sequence

Build **Tier 1 as one feature** (parametric EQ + crossfeed + headroom) for an early, visible win,
then follow with **convolution + AutoEQ** as the differentiator that beats Roon on ease-of-use.
That saves the hard convolution work for when the EQ scaffolding already exists.

## Next step

Ground the Tier-1 design in the actual pipeline: audit `IPcmBridge`, the existing EQ/`LoudnessGain`
path, and how the GStreamer graph is wired, then draft the concrete DSP-chain implementation plan.
