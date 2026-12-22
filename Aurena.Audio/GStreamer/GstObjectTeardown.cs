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
///         How many references a wrapper holds depends on the binding, so <c>Dispose()</c> alone is right on
///         one and a leak on the other.
///     </para>
///     <para>
///         gstreamer-sharp-netcore (macOS and Linux) keeps the reference it was handed and adds a toggle
///         reference on top, then releases only the toggle reference on <c>Dispose()</c>. Measured: a fresh
///         <see cref="Pipeline" /> arrives at reference count 2 and <c>Dispose()</c> leaves it at 1; a
///         <c>Bus</c> from <c>pipeline.Bus</c> arrives at 3 and is left at 2 (one of which is the pipeline's
///         own, legitimately). The object therefore stays alive natively, forever. Nothing reclaims it once
///         the wrapper is disposed: not a second <c>Dispose()</c>, not <c>Unref()</c> <i>after</i>
///         <c>Dispose()</c> (the handle is gone by then, so the call is a no-op), and not a forced
///         <c>GC.Collect()</c>. So on this binding we <c>Unref()</c> first, while the handle is still live.
///     </para>
///     <para>
///         GstSharpBundle (Windows) swaps the reference it was handed for its toggle reference, so the
///         wrapper holds exactly one and <c>Dispose()</c> releases it. An extra <c>Unref()</c> there drops
///         that last reference early. An unparented element is freed under its wrapper, and <c>Dispose()</c>
///         then removes a toggle reference from freed memory: an access violation in
///         <c>g_object_remove_toggle_ref</c>. A bus would be freed while its pipeline still points at it.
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

    // On gstreamer-sharp-netcore, order matters: Unref drops the reference Dispose leaves behind, and it has to
    // happen while the wrapper still holds a live handle. Reversing the two lines silently reinstates the leak.
    private static void ReleaseReference(Object handle)
    {
#if !GST_SHARP_BUNDLE
        handle.Unref();
#endif
        handle.Dispose();
    }
}