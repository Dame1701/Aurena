# Replace the GStreamer C# bindings with Aurena's own thin binding (option C)

**Status: complete.** Every GStreamer call on every OS goes through `Aurena.Audio/GStreamer/Native`; no third-party
binding remains, and Windows ships the official GStreamer runtime at the version CI tests.

## Why
- Two different third-party bindings today: gstreamer-sharp-netcore 0.0.8 (2020, unmaintained) on macOS/Linux, GstSharpBundle 1.24.3-preview6 on Windows.
- Both crash classes seen in CI (ClosureDisposedCB, toggle-ref use-after-free) come from GLibSharp's wrapper machinery, not GStreamer.
- Windows ships GStreamer 1.24.3 inside the bundle while CI tests 1.28.4; bumping depends on someone else's package.

## Shape
- New `Aurena.Audio/GStreamer/Native/`: LibraryImport calls into the GStreamer C API for the ~25 types Aurena uses (Pipeline, Element, ElementFactory, Bus, Message, Caps, Structure, Buffer/MapInfo, Sample, AppSrc, AppSink, Pad, TagList, Discoverer, Event, Query).
- Each GStreamer object held in a SafeHandle that unrefs exactly once; no toggle refs, no signal closures.
- Callbacks through gst_app_src_set_callbacks / gst_app_sink_set_callbacks and bus watches with [UnmanagedCallersOnly] function pointers; pad-added via g_signal_connect_data with a static unmanaged callback and a GCHandle.
- One native-library resolver per OS (bundled framework on macOS, system lib on Linux, bundled official runtime on Windows), reusing GStreamerRuntime's existing path logic.
- Target the oldest GStreamer we ship (1.20, the AppImage floor); newer calls guarded by gst_version at run time. Only accessor functions, never struct fields, except the stable public GstMapInfo.
- Internal by default; public only where plugins (Albums, AudioTransformation) are the named consumers.

## Phases
- Phase 0, spike (this session): core binding (init, objects, pipelines, bus, caps, AppSink), port AudioFileProbe and SourceFormatProbe, green on all three OSes in CI. Deliverable: a PR plus this plan as docs/gstreamer-binding-plan.md with findings.
- Phase 1 (done, PR for `feature/native-gstreamer-phase1`; as built below): non-playback users: encoder + PipelinePump, loudness analyser, silence detection, track preview, duration fix, Mp3DecoderHardening.
  Done only when the two pipeline-leak tests (`GStreamerPcmBridgeDescriptorLeakTests.Analysing_a_track_releases_the_descriptors_it_opened` in Aurena.Tests and `GStreamerPipelineDescriptorLeakTests.Encoding_releases_the_descriptors_its_pipeline_opened` in AudioTransformation) pass on Windows and the `KnownWindowsHandleLeakFact` skip attribute from PR #5 is deleted: under GstSharpBundle each analysis or encode leaks exactly one handle on Windows.
- Phase 2 (done, PR #14; as built below, listening check passed): playback: GStreamerPcmBridge and AlbumPcmProvider behind the existing real-pipeline tests, then listened to on the Mac (bit-perfect, VU, device follow, seek).
  Carry `AlbumPcmProvider`'s `PrerollWatchdog` over unchanged: it works around a decodebin race (aiffparse pushes before decodebin links its pad, and the pipeline never prerolls with nothing on the bus), not a binding bug, so the new binding does not fix it. Check whether playbin3/parsebin avoids the race before dropping it. `AlbumPcmProviderDescriptorLeakTests` guards the provider's teardown.
- Phase 3 (done; as built below): remove gstreamer-sharp-netcore, GstSharpBundle, GLibSharp/GioSharp and GstObjectTeardown; Windows ships the official trimmed 1.28 runtime; CI legs on the oldest and newest supported GStreamer.

## Phase 3 as built

### What moved or went
- `GStreamerRuntime` initialises through `GstNative.Init` (`gst_init_check`) instead of `Gst.Application.Init`. The
  startup path setup is unchanged: the Windows bundled `bin` on `PATH`, `GST_REGISTRY_FORK=no`, the Linux proxy
  resolver, the macOS re-exec with `DYLD_FALLBACK_LIBRARY_PATH` (`MacGStreamerBootstrap`), and the preflight log.
  GLib and GStreamer warnings and criticals still go to GLib's default handler (stderr); the old binding never
  installed a log handler of its own.
- The GLib `ExceptionManager` backstop is deleted rather than ported. It caught managed exceptions thrown out of
  GLibSharp signal closures; there are none now, and every `[UnmanagedCallersOnly]` callback in the binding catches
  its own.
- Deleted: `GstObjectTeardown` and its tests, the `GST_SHARP_BUNDLE` define, `UseBundledWindowsGStreamer`, the
  migration bridge `GstElement.Borrow`, and the package references to gstreamer-sharp-netcore, GstSharpBundle and
  GstSharpBundle.Windows.X64 (GLibSharp and GioSharp came only through them) in `Directory.Packages.props`, Aurena.Audio,
  Albums, AudioTransformation (and its tests), RetroFormats and Aurena.Windows.
- The last tests on the old binding: `SpectrumBandAnalyserScaleTests` builds its reference pipeline with
  `GstPipeline.Parse` and reads the spectrum element's messages through a new `GstMessage.StructureText`
  (`gst_message_get_structure` + `gst_structure_to_string`); the availability checks use `GstElement.IsAvailable`.

### Windows runtime
- `StageGStreamerRuntime` (Aurena.Windows.csproj) downloads `gstreamer-1.0-msvc-x86_64-1.28.4.exe` from
  gstreamer.freedesktop.org into `~/.cache/aurena/gstreamer`, checks the pinned sha256 on every publish, and runs
  `build-scripts/windows/extract-gstreamer-runtime.ps1` to copy the runtime tree to `gstreamer/win-x64`. The version is
  the one the `build-and-test (windows-latest)` leg installs, so what ships is what was tested.
- GStreamer publishes the Windows runtime only as an Inno Setup installer (about 880 MB, development files
  included). On Windows the script installs it silently into a scratch folder, copies the tree out and runs the
  uninstaller, so no install, environment variables or uninstall entry are left behind. The unpacked tree is cached.
  Cross-publishing falls back to innoextract, but release 1.9 cannot read the 1.28 installer (checked: "Could not
  determine setup data version"), so the Windows package is built on Windows; the GstSharpBundle NuGet could be
  cross-published, so this is a small regression for local builds on a Mac.
- `trim-gstreamer.ps1` keeps the same plugin allowlist; its binding-library seeds are now the five libraries
  `GstLibraries` loads. The macOS and Linux bundle checks list the same five (three GStreamer libraries plus glib and
  gobject, which arrive with them) instead of the old bindings' fourteen.
- CI caches the installer, and the installer smoke test checks the installed folder carries
  `gstreamer/win-x64/bin/gstreamer-1.0-0.dll`.

### Deviations and findings
- Bumping GStreamer on Windows is now two properties in Aurena.Windows.csproj (`GStreamerWindowsVersion`,
  `GStreamerWindowsSha256`) plus the CI install step's `GST_VERSION`.
- The oldest-supported CI leg (ubuntu-22.04, GStreamer 1.20) and the newest (ubuntu-latest, Homebrew, the official
  Windows runtime, all 1.28) were already in place from phases 1 and 2.

## Phase 2 as built

### What moved
- No playback code uses `Gst.*`/`GLib.*` any more: `GStreamerPcmBridge`, `VuAnalysisProbe`,
  `GStreamerEqualiserController`, the four sink factories, `AlbumPcmProvider` and `SourceFormatProbe`.
  `GStreamerRuntime` runs the GLib loop through the native binding (`GstMainLoop`).
- Deleted: `BusMessageWatch` (now `GstBus.Watch`), `GStreamerElementExtensions` (now `GstElement.Make` /
  `MakeRequired`), and the phase-0 raw-handle bridges `GstPad.GetStaticPad(nint, ...)` and the public
  `GstTagListView.Borrow`.
- Still on the old binding, for phase 3: `Application.Init` and the `ExceptionManager` backstop in
  `GStreamerRuntime`, `GstObjectTeardown`, and three tests (`SpectrumBandAnalyserScaleTests`,
  `GstObjectTeardownTests`, and the `Gst.ElementFactory` availability checks in a few test classes).

### Binding surface added (all 1.20 API)
- `GstBusWatch`: `gst_bus_create_watch` + `g_source_set_callback` + `g_source_attach` on the default
  context, with an `[UnmanagedCallersOnly]` callback and a `GCHandle` freed by GLib's destroy notify. GLib
  holds the callback data for the length of a delivery in progress, so disposing from any thread is safe.
  The source pointer is kept rather than its id, because `g_source_remove` only searches the global context.
  Each message is lent to the handler with a reference of our own, released when it returns.
- `GstBufferProbe` (`GstPad.AddBufferProbe`): a buffer-only pad probe that maps the buffer read-only and
  hands the observer a span plus the pad's current caps. The VU tap reads the format from the caps per
  buffer and rebuilds its analyser only when it changes, so it needs no event probe and no event-type read.
- `GstAppSrc.SetNeedDataCallback` (`gst_app_src_set_callbacks`) and a timestamped `PushBuffer`;
  `GstAppSink.SetNewSampleCallback` gained an end-of-stream callback.
- `GstPipeline.Remove` (bin remove, then release), `AddShared`, `Flush`, `Seek`; `GstElement.Unlink`;
  `GstMessage.IsFrom`, `ParseWarning`, `MissingPluginDescription` (pbutils).

### Deviations and findings
- **Two more frozen-ABI field accesses.** GStreamer has no setter for a buffer's PTS or duration, only the
  `GST_BUFFER_PTS`/`GST_BUFFER_DURATION` macros, so `GstBufferHead` writes them. `GstNativePlaybackTests`
  proves the offsets by timing a synced sink: written at the wrong place, the stream would finish at once.
  The message source (`GST_MESSAGE_SRC`) is read the same way as the message type already was. The DISCONT
  flag goes through `gst_buffer_set_flags` (1.10).
- **Removed elements are now released.** The bridge used to leave one element unreclaimed per change of
  mode and per sink swap, because a gstreamer-sharp wrapper could not say how many references it held.
  `GstPipeline.Remove` releases it. That makes a stage element's lifetime real, so the bridge has a second
  lock (`_stagesLock`) that a fader, pinned-rate or oversampling change takes while it uses a stage element,
  and the equaliser controller sets bands under its own lock so `Unregister` is a hard fence. `_stagesLock`
  is never taken inside `_lock`.
- **AIFF plays through a fixed chain, not decodebin.** `filesrc ! aiffparse ! source-probe ! audioconvert !
  audioresample ! appsink`, linked before the first state change. decodebin links aiffparse's (always) src
  pad only once it has seen caps on it, and aiffparse pushes from its own task about 30 µs earlier, so the
  first buffer can meet an unlinked pad. A chain linked in advance cannot lose that race. It is the chain
  playbin builds for an AIFF anyway (the probe in the audio-filter's place, then playsink's converter), so the
  bit-perfect caps negotiate the same. Nothing is lost by leaving decodebin out: aiffparse only produces raw
  PCM, so there is nothing to autoplug, and a missing aiffparse falls back to playbin. Streams keep playbin.
  `PrerollWatchdog` stays as the general safety net for every other file. The race never reproduced on macOS
  (60 consecutive playbin AIFF prerolls with no watchdog were clean), so the new
  `An_aiff_prerolls_every_time_with_no_watchdog_to_restart_it` is a guard, not a red-first reproduction; the
  failures were seen on CI's Ubuntu runner. Not checked: whether playbin3/parsebin avoids the race.
- **The pump hang is fixed.** `EncodePcmToStreamAsync` and `AnalysePcmAsync` awaited a pump blocked on a full
  appsrc queue (`block=true`) behind a pipeline that had failed and would never drain it; cancellation cannot
  reach a thread inside `gst_app_src_push_buffer`. Both now set the pipeline to Null before awaiting the pump,
  which flushes appsrc and wakes the push. Red first: a zero-channel stream fails negotiation while an endless
  source keeps pushing; both tests hung for their 15 s limit before the fix.
- Tests added: `GstNativePlaybackTests` (bus watch delivers and releases, disposed watch is silent, timestamps,
  need-data callback, buffer probe bytes and caps, removal releases), the AIFF guard above, and the two hang
  tests. The bridge, provider, descriptor-leak and teardown tests pass unchanged in intent; their sink taps
  moved to `GstBufferProbe` and their test sinks to `GstElement`.

## Phase 1 as built

### What moved
- Every non-playback user is on the native binding and no longer touches `Gst.*`/`GLib.*`: the encoder
  (`AudioEncoder`, `PipelinePump`, all six format descriptors, `AacSettingsViewModel`), the Track Splitter
  (`SilenceDetectionService`, `TrackPreviewService`, `TrackExtractionService`), `GStreamerLoudnessAnalyser`,
  `Mp3DecoderHardening`, `DurationFixService`, and the CD ripper's preview in `LinuxDiscService` (which shares
  `PipelinePump`). Still on the old binding, for phase 2: the playback bridge and its helpers, `AlbumPcmProvider`,
  the sink factories, the equaliser, `VuAnalysisProbe`, `GstObjectTeardown`.
- `KnownWindowsHandleLeakFact` is deleted from both test projects; the two pipeline-leak tests are plain `[Fact]`s.

### Binding surface added (all 1.20 API)
- `GstPipeline`: owns the pipeline and the reference to every element built into it. Dispose sets Null, waits
  for it, then releases everything once, in one place. This replaced the per-site `bus.Release()`, `Destroy()`
  and `Dispose()` calls, which is where the old code's leaks lived.
- `GstElement`: `MakeRequired`, `IsAvailable`, `LinkedBin` (a bin with `sink`/`src` ghost pads, replacing five
  hand-built bins), `QueryPosition`/`QueryDuration`/`SeekSegment`, and `LinkAudioPadsTo` (the decodebin
  pad-added link that four files each wrote out).
- Properties: a set-only indexer through `gst_util_set_object_arg` (GStreamer parses the value to the
  property's own type, so enum nicks, caps strings and numbers need no `GValue`), `SetText` through a string
  `GValue` for file names and URIs (the parser would misread a name that starts with a quote), and an element
  value through an object `GValue` (playbin's `audio-sink`). A property that does not exist throws, where
  GStreamer only logs a warning.
- `GstAppSrc` (`PushBuffer`, `EndOfStream`, `PumpAsync`, which replaced the two copies of the PCM pump in the
  encoder and the loudness analyser), `GstElementFactory` (find, list by class, rank, `CanSinkAnyCaps`),
  `GstCaps.Parse`, `GstTagList.TryGetDouble`.
- The `pad-added` callback is an `[UnmanagedCallersOnly]` static whose user data is the raw pointer of the
  downstream element, not a `GCHandle`: it needs no managed state and so nothing to free. It holds no
  reference, so the target must stay in the same pipeline, which every caller guarantees.

### Deviations and findings
- Types the plugins use had to become `public` (`GstElement`, `GstPipeline`, `GstBus`, `GstMessage`,
  `GstAppSink`, `GstAppSrc`, `GstSample`, `GstTagList` and their enums), because plugins are not
  `InternalsVisibleTo`. The `SafeHandle`s, `GstApi` and raw pointers stay internal.
- `gst_plugin_feature_get_name` does not exist in GStreamer; a factory's name is its `GstObject` name
  (`gst_object_get_name`, freed with `g_free`). Found by the real-registry hardening test, not by reading.
- Two cross-thread lifetime hazards the old binding hid because a disposed wrapper was still a live object:
  `TrackPreviewService.SeekTo` now seeks under the lock that the playing thread takes to withdraw the
  pipeline before releasing it, and `LinuxDiscService` withdraws its playback pipeline under its lock before
  disposing it.
- Tests added: `GstNativePipelineTests` (property errors and kinds, appsrc to appsink round trip, linked bin,
  decodebin pad linking, duration and segment seek, object-valued property, factory rank and listing) and
  `SilenceDetectionServiceTests` (the silence pass had no real-pipeline test). The preview was checked by hand
  on the Mac with a throwaway test (play, position reports, mid-play seek, stop); it is not committed, because
  it needs an audio device.
- CI: `ubuntu-22.04` (GStreamer 1.20.x) added to the `build-and-test` matrix, with the same apt packages and a
  `gst-inspect-1.0 --version` line in the log as proof of the version under test.

## Ordering with open work
- Merge PR #4 (closure crash) and PR #5 (Windows toggle-ref crash) first: they make the shipped app safe now. The spike avoids their files.

## Risks
- Playback regressions (phase 2): mitigated by porting it last, behind tests, with a listening check.
- Linux distro GStreamer range 1.20-1.24: CI leg on the oldest.
- Windows can only be verified in CI.

## Spike findings (phase 0)

### What was built
- `Aurena.Audio/GStreamer/Native/` (~950 lines, 56 `LibraryImport` functions): init and version, a
  per-OS library resolver, three `SafeHandle` kinds (`GstObject`, `GstMiniObject`, plain `GObject`)
  that each release exactly one reference, element/bin/pipeline creation (`factory_make`,
  `parse_launch_full`, `parse_bin_from_description_full`, add, link), state changes, bus polling,
  tag/error/state-changed parsing, caps and structure reads, appsink pull and an appsink
  `new-sample` callback through an `[UnmanagedCallersOnly]` function pointer, and the Discoverer.
- `AudioFileProbe` runs entirely on the new binding. `SourceFormatProbe` reads its pad, caps and tags
  through it.
- Tests: 8 binding tests in `Aurena.Tests/Audio/Native` (including a refcount check that a handle
  holds and releases exactly one reference, and 200 pipelines built and torn down on 8 threads at once,
  the shape that aborts the gstreamer-sharp suites), plus real-file tests for both probes in
  `Albums.Plugin.Tests` (FLAC and WAV rendered by GStreamer). The `AudioFileProbe` real-file tests
  were also run against the old implementation and pass there too, so the port keeps its behaviour.

### Deviations from the plan
- **`SourceFormatProbe.Element` stays a gstreamer-sharp element.** `AlbumPcmProvider` installs it into
  a playbin built with the old binding, and that file belongs to open PR #4. The probe reaches the pad
  through the element's raw handle (`GstPad.GetStaticPad(nint, ...)`), and `NoteTags(Gst.TagList)`
  reads through `GstTagListView.Borrow(handle)`. These two raw-handle bridges, plus
  `GstElement.Borrow(nint)`, are the migration seam phases 1 and 2 need anyway; they go in phase 3.
- **Three struct-field reads besides `GstMapInfo`**, each frozen 1.x ABI with no accessor function:
  `GstMessage.type` (C only has the `GST_MESSAGE_TYPE` macro), `GError.message`, and `GList` nodes
  from the discoverer's stream lists. The appsink callbacks struct is also laid out by hand; it is
  seven pointers in every release from 1.20 to 1.28.
- **Bus polling, not a bus watch**, for the spike. Polling needs no GLib loop and suits the probes and
  every phase-1 user (all run a pipeline to EOS on their own thread). The playback bridge's watch is
  phase 2; the appsink callback already proves the `[UnmanagedCallersOnly]` + `GCHandle` mechanism it
  will use, with GStreamer's destroy notify freeing the handle.
- **`gst_parse_launch` must be `_full` with `FATAL_ERRORS`.** Plain `parse_launch` returns a partial
  pipeline *and* an error for an unknown element; a red test caught it.
- The native binding's `Init` is also called from `GStreamerRuntime` after `Application.Init`, so the
  shipped app proves the resolver at startup and logs the version (a warning below 1.20).

### What the spike showed
- **One library copy, both bindings.** The resolver tries the loader's default search first, so it
  lands on the same `libgstreamer` the old binding loaded (two copies would mean two registries). Its
  fallbacks (bundled framework, Homebrew, the Windows bundle and `GSTREAMER_1_0_ROOT_MSVC_X86_64`)
  mean the binding tests run on macOS even without `DYLD_FALLBACK_LIBRARY_PATH`, which the
  gstreamer-sharp tests cannot.
- **Ownership is simple to state and to test.** Every return is classified as full, floating or
  borrowed in one place (`GstHandles.cs`); a borrowed `GstStructure` is a `ref struct`, so the
  compiler rejects keeping it past its caps — the use-after-free shape the gstreamer-pipeline skill
  warns about can no longer be written.
- **Lifetime bugs of the old binding are absent by construction:** no toggle refs, no wrapper cache,
  no signal closures, no unref deferred onto the GLib loop. A missed `Dispose` is a plain unref on
  the finalizer thread, which GStreamer's atomic refcounts allow.
- **Scope is larger than first counted.** 29 non-test files use gstreamer-sharp (6,500 lines), not 13:
  the encoder format descriptors (`IEncodingFormatDescriptor` exposes `Gst.Element`),
  `LinuxDiscService` (CD ripper), `DurationFixService`, the sink factories and
  `GStreamerElementExtensions`. `RetroFormats.Plugin` references the package too.

### CI (PR 6)
- A spike-only workflow step runs the binding and probe tests on their own before the full run, so a
  later abort cannot hide them.
- **ubuntu-latest (GStreamer 1.28.2): all 16 binding and probe tests pass.** The rest of the run
  fails only on the known descriptor-leak test, as `main` does. The first run also failed the AIFF
  24-bit `AlbumPcmProviderSourceFormatTests` case (no report within 5 s) and aborted in the
  descriptor-leak test; neither recurred on the second run, and the AIFF case passes 5/5 locally.
  After merging `main` (with PR #4) the whole ubuntu job is green.
- **windows-latest (installed 1.28.4): all 16 pass.** The full run then aborts in gstreamer-sharp
  pipelines (`GLib.ToggleRef` in the PCM-bridge and encoder tests) — the class PR #5 fixes.
- **macOS:** all green locally (Homebrew 1.28.10), also without `DYLD_FALLBACK_LIBRARY_PATH`, and the
  16 pass on macos-latest in CI.
- Not established: which `gstreamer-1.0-0.dll` the Windows test host loads — GstSharpBundle's 1.24.3
  or the installed 1.28.4. Both bindings take whichever the loader finds first, so they share it either
  way; the test prints the version, but xUnit hides passing tests' output at this verbosity.
- The 1.20 floor has not been run anywhere: every leg above is 1.28.

### Recommendation: proceed with phases 1-3
The binding is small, its ownership rules are checkable in one file, and it removed the crash classes
by construction rather than by care. Nothing found argues against it. Conditions:
- Merge PRs #4 and #5 first, as planned: the old binding stays in the shipped app until phase 2.
- **Bring the oldest-GStreamer CI leg forward from phase 3 to the start of phase 1** (an Ubuntu 22.04
  container, 1.20). The hand-laid structs are the binding's one real version risk, and every leg today
  is 1.28.
- Phase 1 needs three pieces the spike did not: typed property set/get through `GValue`
  (`g_value_init`/`g_object_set_property`), the registry and plugin-feature rank calls
  (`Mp3DecoderHardening`), and queries/seek events. Do those first; the users then port mechanically.

### Revised effort (sessions of this size)
| Phase | Scope | Estimate |
|---|---|---|
| 1 | Done when the two Windows pipeline-leak tests pass and `KnownWindowsHandleLeakFact` is deleted. GValue properties, registry, queries/seek, appsrc push, tag setter; port encoder + `PipelinePump` + format descriptors, loudness, silence detection, track preview/extraction, duration fix, `Mp3DecoderHardening`, `LinuxDiscService`; 22.04 CI leg | 3 |
| 2 | Bus watch on a GLib loop, `pad-added`, pad probes (VU), playbin/sink properties; port `GStreamerPcmBridge`, `AlbumPcmProvider`, `VuAnalysisProbe`, equaliser, sink factories; listening check on the Mac | 3-4 |
| 3 | Remove both packages and `GstObjectTeardown`; Windows ships the official trimmed runtime (replaces the GstSharpBundle content files `TrimBundledGStreamer` works on); drop the raw-handle bridges | 2 |

About 8-9 sessions in all. The binding itself should end near 2,000 lines; the larger cost is porting
6,500 lines of callers and re-verifying playback by ear.
