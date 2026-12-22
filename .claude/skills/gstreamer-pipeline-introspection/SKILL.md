---
name: gstreamer-pipeline-introspection
description: Apply when Aurena code needs to know what a media file is — codec, sample rate, bit depth, channels, duration, tags — or when it creates a GStreamer pipeline, a Discoverer, or handles GstCaps/GstStructure/GstPad through gstreamer-sharp. Catches a second decode pipeline being opened over a file that is already playing, and the native-reference lifetime mistakes that turn into crashes somewhere else entirely.
user-invocable: false
---

# GStreamer: ask the pipeline you already have

Two rules, both learned from a hard crash:

1. **The pipeline that is playing a file is what describes that file.** Never open a second one to ask
   about a file the first one already has open.
2. **A native reference handed to you is either yours to release or borrowed from something else.**
   Get that wrong and the process dies in an unrelated thread, minutes later, with a stack that
   implicates nothing you wrote.

---

## The bug pattern: a probe on the play path

`AudioFileProbe` (a `GstDiscoverer`) existed for the track-info dialog — a user opens a dialog, one
file gets opened, once. Reusing it to fill the transport's source readout looked like sharing one
truth between two callers. It was not: it put a **second full decode pipeline over the same file, at
the exact moment playback was building the first one**, on every track load.

The observed result, with a probe still running from the previous track:

```
thread 42  src:src                 appsrc need-data → managed callback (the PCM bridge)
thread 23  .NET TP Worker          gst_discoverer_discover_uri   ← probe 1
thread 28  .NET TP Worker          gst_discoverer_discover_uri   ← probe 2
threads 44-49  id3demux0/1/2, mpegaudioparse0/1/2   ← three mp3 decode chains at once
thread 18  GStreamer GLib Loop     managed bus handler → assembly load → GC suspending every thread
```

Aurena crashed in `mpg123`'s `start` vfunc on one of those chains — a `ret` to address `0x1`
(`pc = lr = far = 1`, `EXC_BAD_ACCESS`/`SIGBUS`, PC alignment). Native corruption, no managed
exception, nothing catchable.

**"It runs off the load path" means off the UI thread. It does not make a second decode pipeline
free.** A dialog asking about one file on demand and playback asking about every track it loads are
not the same caller.

## What to use instead

Everything the transport needs is already in the playing pipeline. No probe, no extra element beyond
one passthrough:

| Fact | Where it comes from | How |
|---|---|---|
| Codec name | `TAG` message on that pipeline's own bus | `message.ParseTag()` → `GetString(TAG_AUDIO_CODEC)`, e.g. `"Free Lossless Audio Codec (FLAC)"`, `"MPEG-1 Layer 3 (MP3)"`, `"Uncompressed 24-bit PCM audio"` |
| Sample rate the file is in | the appsink's negotiated caps | leave `rate` unconstrained in the requested caps and the negotiated rate *is* the source rate |
| Bit depth, true channel count | an `identity` set as playbin's **`audio-filter`** | its sink pad's `CurrentCaps` — this sits *before* playbin's convert/resample, so `S16LE`/`S24_32LE`/`S32LE` and a mono file's single channel all survive |
| Duration | `QueryDuration` on the pipeline | already prerolled; no second open |

Read at the `StateChanged`→`Paused` bus message (preroll is complete, so the decoder has negotiated).
Tags and preroll arrive **in either order**, so make the read idempotent and report only when the
answer changes — see `PipelineSourceFormat` and `AlbumPcmProvider.TryReportSourceFormat`.

`Discoverer` remains correct for a **user-initiated, one-at-a-time** question about a file nothing is
playing (the track-info dialog). It is never correct per track, never on the play path, and never
concurrently with itself.

## Native reference ownership (gstreamer-sharp)

Measured on this binding, by reading the refcount straight out of the object
(`Marshal.ReadInt32(handle, 8)` — GObject and GstMiniObject both keep it at offset 8):

- **Owned — yours to release.** `Pad.CurrentCaps` (11 → 10 on `Dispose()`),
  `Element.GetStaticPad` (4 → 3), `DiscovererStreamInfo.Caps`. Dispose them.
- **Borrowed — never release, never outlive the owner.** `Caps.GetStructure(n)` points *into* the
  caps. The binding marks it non-owning, so nothing frees it — but it dangles the moment the caps go.

The trap those two combine into:

```csharp
// WRONG: the Caps wrapper is unreachable the instant GetStructure returns, so our reference is
// released only when a finalizer runs — and the binding then defers that unref onto the GLib loop
// via Timeout.Add(50).
if (audioStream?.Caps?.GetStructure(0) is { } structure)
{
    codec = FormatCodec(structure);
}

// RIGHT: one using block, every read of the structure inside it.
using (var caps = audioStream?.Caps)
{
    if (caps?.GetStructure(0) is { } structure)
    {
        codec = FormatCodec(structure);
    }
}
```

**How bad the wrong version is depends on who else owns the caps, so check before claiming a
use-after-free.** Measured for the `Discoverer` case above: the caps sit at refcount 2 — the
`DiscovererStreamInfo` owns the other — so our reference is never the last one and the structure stays
valid. That one is a *leak*, held for an unbounded time. It becomes a real use-after-free wherever the
wrapper does hold the only reference — `Pad.CurrentCaps` once the pad has renegotiated and dropped its
own — and then the caps are freed under a structure still being read, on the GLib loop thread, tens of
milliseconds later. Write the `using` version everywhere; the shape is the same and only the blast
radius differs.

To settle which case you are in, read the refcount straight out of the object:
`Marshal.ReadInt32(caps.Handle, 8)`.

Also:

- **Take a static pad once and hold it.** Each get/dispose cycle leaves the element one reference
  higher than it found it, so asking per bus message leaks a reference per message.
- **`ElementFactory.Find` and `ElementFactory.ListGetElements` are transfer-full too** (measured: a
  factory arrives at refcount 3, `Dispose()` returns it to 2). Enumerating ~125 audio decoders and
  disposing none crashed the *test host* in `GLib.SignalClosure.Dispose` with a `NullReferenceException`
  — 125 finalizer-deferred unrefs landing on the GLib loop. The symptom appeared nowhere near the cause,
  which is the whole reason this rule is absolute.
- **Pipelines and buses need `GstObjectTeardown`** (`Destroy()` / `Release()`), not `Dispose()` —
  on gstreamer-sharp-netcore (macOS, Linux) `Dispose()` alone leaks, and a leaked pipeline holds two
  file descriptors. **The two bindings differ here:** netcore's `Gst.Object` wrapper keeps the reference
  it was handed *plus* a toggle reference (fresh element 2, pipeline 2, `pipeline.Bus` 3), so teardown
  needs Unref then Dispose; GstSharpBundle (Windows) swaps the handed reference for its toggle
  reference, so its wrapper holds exactly one and Unref+Dispose frees the object and then crashes in
  `g_object_remove_toggle_ref` (0xC0000005). `GstObjectTeardown` branches on `GST_SHARP_BUNDLE`; never
  call `Unref()` on a GObject wrapper anywhere else. Do **not** extrapolate its rule to other objects
  either (for a pad or caps, `Dispose()` alone is already exactly right, and Unref+Dispose would
  over-release and destroy something still in use).
- **Never let a finalizer release a GStreamer object** you can release deterministically. The deferred
  unref runs on the GLib loop at an arbitrary later moment, which is precisely when the object is
  still in use somewhere.

## Binding limitation worth knowing before you design around it

`GLib.Signal.Emit` **cannot emit a signal that returns a value.** It passes an uninitialised `GValue`,
GLib refuses it, and you get `null` plus:

```
GLib-GObject-CRITICAL: return value 'GstPad' for signal "get-audio-pad" is of type '(null)'
```

So playbin's `get-audio-pad` / `get-audio-tags` action signals are unavailable from managed code. That
is why the `audio-filter` element above is the route to the decoder's own caps: it is an element we
hold, reachable through plain pad API.

## Why concurrent decode pipelines are genuinely dangerous, not just wasteful

The rule at the top is not only about CPU. **`libmpg123` is thread-unsafe on decoder creation**, and it
is what GStreamer picks for mp3 by default (`mpg123audiodec`, rank primary 256).

`mpg123_new()` → `INT123_frame_init_par()` → `INT123_getcpuflags()` runs **per decoder instance**, with
no once-guard and no lock, and it:

1. installs a **process-wide** `SIGILL` handler via `sigaction`,
2. `sigsetjmp`s into a **single global** `_jmpbuf` (the library has no TLS at all),
3. executes a NEON instruction to see whether it faults, then restores the handler.

Two threads creating mp3 decoders at the same moment race that one buffer, and a `siglongjmp` then
restores a foreign or half-written context — execution resumes at a garbage address. Measured on this
machine: 1 thread × 900 inits is clean; **3, 8 and 16 threads all SIGBUS**, with `pc = lr = far = 0x1`
and `x2` pointing into `jmpbuf`. The same race against `avdec_mp3float` survived 4800 inits.

So "two pipelines over one file" is not a performance note. Creating a second mp3 decoder while one is
being created can kill the process, and the crash surfaces on an unrelated thread with a stack that
implicates GStreamer rather than us.

Aurena now defuses this at startup: `Mp3DecoderHardening` (called from `GStreamerRuntime`) drops
`mpg123audiodec` to `GST_RANK_NONE` **when another mp3 decoder is installed**, so decodebin picks
`atdec` on macOS or libav elsewhere. Verified end to end: 8 threads building decodebin mp3 graphs
simultaneously is a reliable `SIGBUS` with mpg123 at its shipped rank, and 1200 such graphs are clean
once it is demoted. Where mpg123 is the *only* mp3 decoder it is kept and a warning is logged —
an app that cannot play mp3 at all is a worse bug than a race.

`GST_PLUGIN_FEATURE_RANK=mpg123audiodec:<rank>` still overrides the whole decision, so the hazard can
be put back for testing without a code change.

Rank is GStreamer's merit, and `GST_RANK_NONE` is its `MERIT_DO_NOT_USE`: it removes a factory from
autoplugging while leaving it constructible by name. Unlike DirectShow merit, a rank set at runtime is
**process-local** — it is never written to the registry, so it cannot affect other applications.

## Reading a crash like this

Corruption from any of the above surfaces as a native crash in a thread that did nothing wrong. Do not
look for a managed exception or a stack trace that names our code.

- `pc = lr = far = 1` is a `ret` to a smashed return address, not a call through a null pointer.
- Symbolicate the real frame: `objdump -d --disassemble-symbols=_<fn> /opt/homebrew/lib/<dylib>` and
  find the instruction at the reported `+offset`. If it is the instruction *after* a `blr x8` where
  `x8` came from `[class_ptr + N]`, the crash is inside that vfunc, not in the caller.
- Count what was running: multiple `mpegaudioparse*`/`id3demux*` threads, or more than one
  `gst_discoverer_discover_uri`, means concurrent decode chains — start there.
