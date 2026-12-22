// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using Aurena.Audio.GStreamer.Native;
using Aurena.Audio.Pcm;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio.GStreamer;

/// <summary>
///     The VU meter's tap: a read-only buffer probe that hands whatever passes to
///     <see cref="SpectrumBandAnalyser" /> and publishes the band levels it produces.
///     <para>
///         A probe rather than an element, and that is the whole point. An element has to negotiate caps,
///         and the <c>spectrum</c> element does not list <c>S24_32LE</c> on its pads, so a 24-bit FLAC would
///         need an <c>audioconvert</c> that bit-perfect output exists to remove. A probe takes no part in
///         negotiation, cannot write to the buffer it is shown, and reads every format the bus can carry. One
///         implementation serves both modes, so the meter cannot change character when the mode is toggled.
///     </para>
///     <para>
///         Where it observes from is <see cref="GStreamerPcmBridge" />'s decision, not this class's.
///     </para>
/// </summary>
internal sealed class VuAnalysisProbe(IMemoryMessageBus messageBus, ILogger logger)
{
    private GstBufferProbe? _probe;

    /// <summary>
    ///     Start observing <paramref name="pad" />, replacing whatever was being observed before. Takes over
    ///     releasing the caller's reference to the pad.
    /// </summary>
    internal void Attach(GstPad pad)
    {
        Detach();
        using (pad)
        {
            // Each attachment gets its own tap, so a call still in flight on the old probe after Detach cannot
            // touch the state of the new one.
            _probe = pad.AddBufferProbe(new Tap(messageBus, logger).OnBuffer);
        }
    }

    /// <summary>Stop observing. The tap may see one more buffer that was already in flight.</summary>
    internal void Detach()
    {
        _probe?.Dispose();
        _probe = null;
    }

    // Runs on the GStreamer streaming thread. The analysis is measured at 0.3% of real time for stereo
    // 44.1 kHz, so it is done inline: a copy and a queue would cost more than the arithmetic does.
    private sealed class Tap(IMemoryMessageBus messageBus, ILogger logger)
    {
        private SpectrumBandAnalyser? _analyser;
        private PcmFormat _format;
        private bool _tripped;

        public void OnBuffer(GstProbedBuffer buffer)
        {
            if (_tripped)
            {
                return;
            }

            try
            {
                // The shape is read from the caps on the pad rather than from the bridge's bus format: in the
                // ordinary chain this pad sits downstream of an audioconvert. A renegotiation mid-stream is a
                // different stream as far as the maths is concerned, so a new format means a new analyser.
                var format = ReadFormat(buffer);
                if (format != _format)
                {
                    _format = format;
                    _analyser = format.IsValid ? new SpectrumBandAnalyser(format) : null;
                }

                // Null for as long as the caps say something this cannot read: the meter goes quiet, the audio
                // does not.
                if (_analyser is not null && _analyser.Append(buffer.Data))
                {
                    // PublishSync, for the reason it exists: this is an audio callback, and the meter's
                    // subscribers marshal to the UI thread themselves (see ViewModelBase.SubscribeOnUi).
                    messageBus.PublishSync(new SpectrumLevelChangedEvent(_analyser.Levels));
                }
            }
            catch (Exception ex)
            {
                // The meter is worth less than the audio. A tap that trips goes quiet until the next attach.
                logger.LogWarning(ex, "PCM bridge: the VU tap threw while reading the stream — levels stopped");
                _tripped = true;
            }
        }

        // The stream shape the pad's caps describe, or an invalid format when they describe something this
        // cannot read.
        private static PcmFormat ReadFormat(GstProbedBuffer buffer)
        {
            using var caps = buffer.PadCaps();
            if (caps is null || !caps.TryGetStructure(0, out var structure)
                || !structure.Name.StartsWith("audio/x-raw", StringComparison.Ordinal)
                || structure.GetString("layout") != "interleaved"
                || PcmSampleFormatExtensions.FromGStreamerFormat(structure.GetString("format")) is not { } sampleFormat
                || !structure.TryGetInt("rate", out var rate)
                || !structure.TryGetInt("channels", out var channels))
            {
                return default;
            }

            var format = new PcmFormat(rate, channels, sampleFormat);
            return format.IsValid ? format : default;
        }
    }
}
