// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Gst;
using Object = Gst.Object;

namespace Aurena.Audio.GStreamer;

/// <summary>
///     The only correct way to finish with a GStreamer object we own a reference to.
/// </summary>
/// <remarks>
///     <para>
///         <c>Dispose()</c> alone does <b>not</b> free these objects. gstreamer-sharp hands back a wrapper
///         holding one more reference than <c>Dispose()</c> releases — measured: a fresh <see cref="Pipeline" />
///         arrives at reference count 2 and <c>Dispose()</c> leaves it at 1; a <c>Bus</c> from
///         <c>pipeline.Bus</c> arrives at 3 and is left at 2 (one of which is the pipeline's own, legitimately).
///         The object therefore stays alive natively, forever. Nothing in managed code reclaims it: not a
///         second <c>Dispose()</c>, not <c>Unref()</c> <i>after</i> <c>Dispose()</c> (the wrapper's handle is
///         gone by then, so the call is a no-op), and not a forced <c>GC.Collect()</c> with finalizers
///         drained. All of those were measured and all of them leak.
///     </para>
///     <para>
///         Every pipeline owns a bus, and every bus owns a <c>GstPoll</c> — which on any platform without
///         eventfd (macOS) is a socketpair. So each pipeline that is never freed permanently holds two file
///         descriptors.
///     </para>
///     <para>
///         That is not a slow bleed. GLib's <c>g_poll</c> falls back to <c>select()</c> on macOS, and
///         <c>select()</c> cannot see a descriptor numbered at or above <c>FD_SETSIZE</c> (1024). Once leaked
///         pipelines push descriptor numbers past that line, <c>__darwin_check_fd_set_overflow</c> raises
///         <c>os_fault_with_payload</c> and GLib logs a warning on <b>every</b> main-loop iteration. The loop
///         thread then spends all its time formatting log messages and never reaches
///         <c>g_main_context_dispatch</c>, so bus messages stop being delivered — the spectrum element's
///         levels among them. The VU meter freezes, audio carries on regardless (it runs on GStreamer's
///         streaming threads, not the GLib loop), and nothing is logged anywhere: nothing throws, the loop is
///         alive, and GLib's flood goes to stderr, which for a Finder-launched .app bundle goes nowhere. A
///         restart is the only recovery. The per-track analysis pipelines are what get there first — a
///         library loudness sweep crosses 1024 descriptors after a few hundred tracks.
///     </para>
///     <para>
///         Releasing the pipeline is only half of it: a message popped off a bus (<c>TimedPop</c> /
///         <c>TimedPopFiltered</c>) is an owned reference too, and it holds a reference to its source
///         element. Leak the message and you root the whole graph, so the pipeline never reaches zero and
///         its bins' child buses keep their descriptors — the same two-per-run leak by another route. Every
///         popped message must be disposed (<c>using var msg = bus.TimedPop(...)</c>).
///     </para>
///     <para>
///         Public because AudioTransformation.Plugin builds pipelines of its own (encode, waveform,
///         silence-detect, extraction, disc preview) and needs the same teardown.
///         Guarded by <c>GStreamerPcmBridgeDescriptorLeakTests</c> and
///         <c>GStreamerPipelineDescriptorLeakTests</c>. Use these for every pipeline and every bus
///         reference we take, always.
///     </para>
/// </remarks>
public static class GstObjectTeardown
{
    /// <summary>
    ///     Stops <paramref name="pipeline" /> and releases our reference, so its bus — and the two file
    ///     descriptors behind it — are actually returned to the process.
    /// </summary>
    public static void Destroy(this Pipeline pipeline)
    {
        pipeline.SetState(State.Null);
        ReleaseReference(pipeline);
    }

    /// <summary>
    ///     Releases the reference we were handed for <paramref name="gstObject" /> — a bus from
    ///     <c>pipeline.Bus</c>, or an element we own outright such as a standalone <c>playbin</c> probe. Any
    ///     reference held by a parent is untouched, so a bus still survives until its pipeline is destroyed.
    /// </summary>
    public static void Release(this Object gstObject) => ReleaseReference(gstObject);

    // Order matters: Unref drops the reference Dispose leaves behind, and it has to happen while the wrapper
    // still holds a live handle. Reversing these two lines silently reinstates the leak.
    private static void ReleaseReference(Object handle)
    {
        handle.Unref();
        handle.Dispose();
    }
}