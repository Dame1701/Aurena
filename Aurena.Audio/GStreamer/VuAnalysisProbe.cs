// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using Aurena.Audio.Pcm;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Gst;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio.GStreamer;

/// <summary>
///     The VU meter's tap: a read-only pad probe that hands whatever passes to
///     <see cref="SpectrumBandAnalyser" /> and publishes the band levels it produces.
///     <para>
///         A probe rather than an element, and that is the whole point. An element has to negotiate caps,
///         and the <c>spectrum</c> element that used to do this job does not list <c>S24_32LE</c> on its
///         pads — so a 24-bit FLAC either went through an <c>audioconvert</c> that bit-perfect output
///         exists to remove, or played with the bars sitting still. A probe takes no part in negotiation,
///         cannot write to the buffer it is shown, and reads every format the bus can carry. One
///         implementation serves both modes, so the meter cannot change character when the mode is
///         toggled.
///     </para>
///     <para>
///         Where it observes from is <see cref="GStreamerPcmBridge" />'s decision, not this class's.
///     </para>
/// </summary>
internal sealed class VuAnalysisProbe(IMemoryMessageBus messageBus, ILogger logger)
{
    // Held so the GC cannot collect the delegate the native probe is calling through.
    private PadProbeCallback? _callback;

    private SpectrumBandAnalyser? _analyser;
    private Pad? _pad;
    private ulong _probeId;

    // The buffer's bytes, copied out to be read. Reused rather than allocated per buffer: at ~200 buffers
    // a second a fresh array each time is pure garbage, and MapInfo.Data would make one on every access.
    private byte[] _scratch = [];

    /// <summary>
    ///     Start observing <paramref name="pad" />, replacing whatever was being observed before. Only
    ///     called with the pipeline in NULL, alongside the linking that decided which pad it is.
    /// </summary>
    internal void Attach(Pad pad)
    {
        Detach();

        // The stream shape is read from the caps that reach the pad rather than from the bridge's bus
        // format: in the ordinary chain this pad sits downstream of an audioconvert, and what it carries
        // is whatever the chain negotiated. Attaching happens with the pipeline in NULL, so the caps
        // event that follows is what normally builds the analyser — reading the pad here only covers a
        // pad that had already negotiated when the probe arrived.
        using (var negotiated = pad.CurrentCaps)
        {
            _analyser = ReadFormat(negotiated) is { } format ? new SpectrumBandAnalyser(format) : null;
        }

        _pad = pad;
        _callback = OnPadData;
        _probeId = pad.AddProbe(PadProbeType.Buffer | PadProbeType.EventDownstream, _callback);
    }

    /// <summary>
    ///     Stop observing. Must happen <i>before</i> the element owning the pad leaves the bin — a probe
    ///     left on a pad whose element has been removed and forgotten is attached to freed memory.
    /// </summary>
    internal void Detach()
    {
        if (_pad is null)
        {
            return;
        }

        _pad.RemoveProbe(_probeId);
        _pad = null;
        _callback = null;
        _analyser = null;
        _probeId = 0;
    }

    // Runs on the GStreamer streaming thread, and must never throw into the native frame — an exception
    // unwinding from here takes the pipeline down. The analysis is measured at 0.3% of real time for
    // stereo 44.1 kHz, so it is done inline rather than handed to another thread: a copy and a queue
    // would cost more than the arithmetic does.
    private PadProbeReturn OnPadData(Pad pad, PadProbeInfo info)
    {
        try
        {
            if ((info.Type & PadProbeType.EventDownstream) != 0)
            {
                OnEvent(info);
                return PadProbeReturn.Ok;
            }

            if ((info.Type & PadProbeType.Buffer) != 0)
            {
                OnBuffer(info);
            }
        }
        catch (Exception ex)
        {
            // The meter is worth less than the audio. A tap that trips goes quiet; it does not take the
            // stream with it.
            logger.LogWarning(ex, "PCM bridge: the VU tap threw while reading the stream — levels stopped");
            _analyser = null;
        }

        return PadProbeReturn.Ok;
    }

    private void OnEvent(PadProbeInfo info)
    {
        // Disposed, like every wrapper below — see the note on the buffer.
        using var carried = info.Event;
        if (carried is not { Type: EventType.Caps })
        {
            return;
        }

        // A renegotiation mid-stream is a different stream as far as the maths is concerned: the band
        // edges follow the rate and the decode follows the width.
        using var caps = carried.ParseCaps();
        _analyser = ReadFormat(caps) is { } format ? new SpectrumBandAnalyser(format) : null;
    }

    private void OnBuffer(PadProbeInfo info)
    {
        // Null until the caps have said what this is, and again for as long as they say something this
        // cannot read: the meter goes quiet, the audio does not.
        if (_analyser is null)
        {
            return;
        }

        // Disposed, and it matters far more than it looks. Reading info.Buffer hands back a wrapper
        // holding a reference of its own; one that is merely dropped is cleaned up by ~MiniObject, which
        // does not unref on the finalizer thread but schedules a 50 ms GLib timeout to do it on the main
        // loop. At ~200 buffers a second that is a flood of sources and closures landing on the same
        // thread the pipeline's bus messages are dispatched on, and the process aborts inside gobject —
        // a crash in the bus handler, nowhere near the probe that caused it. Every wrapper this class
        // creates is disposed for the same reason.
        using var buffer = info.Buffer;
        if (buffer is null || !buffer.Map(out var map, MapFlags.Read))
        {
            return;
        }

        bool completed;
        try
        {
            var size = (int)map.Size;
            if (_scratch.Length < size)
            {
                _scratch = new byte[size];
            }

            // Copied from the mapped pointer rather than read through MapInfo.Data, which allocates a
            // fresh array per access. The copy is also what makes the read unambiguously read-only.
            Marshal.Copy(map.DataPtr, _scratch, 0, size);
            completed = _analyser.Append(_scratch.AsSpan(0, size));
        }
        finally
        {
            buffer.Unmap(map);
        }

        if (completed)
        {
            // PublishSync, for the reason it exists: this is an audio callback, and the meter's
            // subscribers marshal to the UI thread themselves (see ViewModelBase.SubscribeOnUi), so
            // nothing here waits on a queue or on a handler.
            messageBus.PublishSync(new SpectrumLevelChangedEvent(_analyser.Levels));
        }
    }

    // The shape of the stream the caps describe, or null when they describe something this cannot read —
    // in which case the meter stays still and the audio is untouched, which is the right way round.
    private static PcmFormat? ReadFormat(Caps? caps)
    {
        if (caps is null || caps.Size == 0)
        {
            return null;
        }

        using var structure = caps.GetStructure(0u);
        if (structure is null
            || !structure.Name.StartsWith("audio/x-raw", StringComparison.Ordinal)
            || structure.GetString("layout") != "interleaved")
        {
            return null;
        }

        if (PcmSampleFormatExtensions.FromGStreamerFormat(structure.GetString("format")) is not { } sampleFormat
            || !structure.GetInt("rate", out var rate)
            || !structure.GetInt("channels", out var channels))
        {
            return null;
        }

        var format = new PcmFormat(rate, channels, sampleFormat);
        return format.IsValid ? format : null;
    }
}
