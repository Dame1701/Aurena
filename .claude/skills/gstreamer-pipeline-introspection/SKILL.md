---
name: gstreamer-pipeline-introspection
description: Apply when Aurena code needs to know what a media file is — codec, sample rate, bit depth, channels, duration, tags — or when it creates a GStreamer pipeline, a Discoverer, or handles GstCaps/GstStructure/GstPad through Aurena's own binding (Aurena.Audio/GStreamer/Native). Catches a second decode pipeline being opened over a file that is already playing, and the native-reference lifetime mistakes that turn into crashes somewhere else entirely.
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

## Native reference ownership (Aurena's binding)

Every GStreamer call goes through `Aurena.Audio/GStreamer/Native` (LibraryImport, GStreamer 1.20 API).
Each wrapper holds **exactly one** reference, in a SafeHandle (`GstObjectHandle` / `GstMiniObjectHandle`),
and `Dispose()` releases it, once. Which constructor wraps a pointer says who owns it:

- `TakeFull` — the call returned a reference that is now ours (`gst_element_get_static_pad`,
  `gst_pad_get_current_caps`, `gst_element_get_bus`, `gst_element_factory_find`). Dispose it.
- `TakeFloating` — a newly made element; the floating reference is sunk so we own one.
- `Ref` — a pointer GStreamer only lent us (a callback argument); we add a reference of our own.
- **Borrowed, never wrapped** — `GstStructure` from `GstCaps.TryGetStructure` points *into* the caps.
  Read it inside the caps' `using` and never keep it past that.

`GstPipeline` owns the pipeline and the reference to every element built into it (`Add`, `Get`); its
`Dispose()` sets Null, waits for it, then releases everything once. Do not dispose an element the
pipeline already owns. `GstPipeline.Remove` releases a removed element.

To check a count while debugging, read it straight out of the object: `Marshal.ReadInt32(pointer, 8)`
(GObject and GstMiniObject both keep it at offset 8).

Also:

- **Take a static pad once and hold it** rather than asking per bus message.
- **Native callbacks are `[UnmanagedCallersOnly]` and must never throw**: an exception unwinding into
  GLib kills the process. Every callback in the binding catches; a new one must too. The delegate behind
  it is rooted by a `GCHandle` that GLib frees through the destroy notify, so disposing a watch or probe
  from any thread is safe.
- **Never leave a release to a finalizer** when you can dispose deterministically: a pipeline that is
  never released keeps its bus and the two file descriptors behind it, and past `FD_SETSIZE` GLib's
  `select()`-based poll on macOS starves the VU meter.
- **Read frozen-ABI struct fields only where GStreamer has no accessor** (`GstTypes.cs` lists them,
  each proved by a test). Prefer an accessor function whenever one exists in 1.20.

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
