// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Globalization;
using System.Text.RegularExpressions;
using Aurena.Audio;
using Aurena.Audio.GStreamer;
using Aurena.Audio.Pcm;
using Aurena.Core;
using Gst;
using Gst.App;
using Microsoft.Extensions.Logging.Abstractions;
using Buffer = Gst.Buffer;
using ElementFactory = Gst.ElementFactory;

namespace Aurena.Tests.Audio;

// The one comparison that can only be made while both exist: the same audio through the GStreamer
// `spectrum` element the meter used to read, and through the managed analyser that replaced it, with the
// ten band levels held up against each other.
//
// It is the calibration, not a detail. The meter's decay rate, its tooltip, the volume-tap tests and every
// user's sense of what their music looks like are all tuned against the numbers the element produced, so
// an analyser that resolved frequency perfectly well on a different scale would still be a visible
// regression. If this ever goes red, something has changed the meter — decide whether that was intended
// before adjusting the tolerance.
//
// Deliberately NOT deleted along with the element: the element outlives the pipeline it was removed from
// (it is still in every GStreamer install), so the comparison stays available, and skips where it is not.
public class SpectrumBandAnalyserScaleTests
{
    private const int SampleRate = 44100;
    private const int Channels = 2;

    // Band levels map −80…0 dBFS onto 0–1, so 0.01 is 0.8 dB. Measured here the two agree to within 0.001
    // across all ten bands — the analyser is a port of the element's arithmetic, not an approximation of
    // it — so this leaves an order of magnitude of headroom for the boundary frames landing in a different
    // interval on each side, and still fails long before a change would be visible in the bars.
    private const double Tolerance = 0.01;

    [Fact]
    public void The_managed_analyser_reads_a_tone_where_the_element_did()
    {
        if (!SpectrumElementAvailable())
        {
            return; // No usable GStreamer runtime, or no spectrum element to compare against — skip.
        }

        // Every band given its own amplitude, so the comparison sees ten distinct readings rather than one
        // peak and nine floors — a scale error in the quiet bands is exactly what would go unnoticed.
        var pcm = Sweep(TimeSpan.FromSeconds(1));

        var element = LevelsFromSpectrumElement(pcm);
        var managed = LevelsFromAnalyser(pcm);

        Assert.NotEmpty(element);
        Assert.NotEmpty(managed);

        for (var band = 0; band < SpectrumBandAnalyser.Bands; band++)
        {
            Assert.True(
                Math.Abs(element[band] - managed[band]) <= Tolerance,
                $"Band {band} reads {managed[band]:F3} from the analyser and {element[band]:F3} from the "
                + $"spectrum element — {Math.Abs(element[band] - managed[band]) * 80:F1} dB apart. The "
                + "meter is calibrated against the element, so the bars have changed character."
                + $"\n  element: {string.Join(", ", element.Select(l => l.ToString("F3")))}"
                + $"\n  managed: {string.Join(", ", managed.Select(l => l.ToString("F3")))}");
        }
    }

    // Each band's centre frequency at a different level, spread across the scale the meter draws.
    private static byte[] Sweep(TimeSpan duration)
    {
        var format = PcmFormat.StereoFloat(SampleRate);
        var frames = (int)(duration.TotalSeconds * SampleRate);
        var pcm = new byte[frames * format.BytesPerFrame];

        // The transform length the element uses for ten bands, and so the spacing of the band centres.
        const int windowLength = 2 * SpectrumBandAnalyser.Bands - 2;

        for (var frame = 0; frame < frames; frame++)
        {
            var time = (double)frame / SampleRate;
            var value = 0d;
            for (var band = 1; band < SpectrumBandAnalyser.Bands; band++)
            {
                var amplitude = 0.3d / band;
                value += amplitude * Math.Sin(2 * Math.PI * (band * (double)SampleRate / windowLength) * time);
            }

            for (var channel = 0; channel < Channels; channel++)
            {
                System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(
                    pcm.AsSpan((frame * Channels + channel) * sizeof(float)), (float)value);
            }
        }

        return pcm;
    }

    private static float[] LevelsFromAnalyser(byte[] pcm)
    {
        var analyser = new SpectrumBandAnalyser(PcmFormat.StereoFloat(SampleRate));
        var sets = new List<float[]>();

        // Fed in 20 ms blocks, as a provider would, so the interval boundaries fall inside a block exactly
        // as they do in the pipeline.
        var blockBytes = SampleRate / 50 * PcmFormat.StereoFloat(SampleRate).BytesPerFrame;
        for (var offset = 0; offset < pcm.Length; offset += blockBytes)
        {
            if (analyser.Append(pcm.AsSpan(offset, Math.Min(blockBytes, pcm.Length - offset))))
            {
                sets.Add([.. analyser.Levels]);
            }
        }

        return Average(sets);
    }

    // The element, in the smallest pipeline that will run it, read by polling its bus rather than by
    // signal watch — the messages are the point, and polling needs no main loop to be running.
    private static float[] LevelsFromSpectrumElement(byte[] pcm)
    {
        var pipeline = new Pipeline("spectrum-reference");
        var source = new AppSrc("src")
        {
            Caps = Caps.FromString(PcmFormat.StereoFloat(SampleRate).ToCaps()),
            Format = Format.Time
        };

        var spectrum = ElementFactory.Make("spectrum", "spectrum")!;
        spectrum["bands"] = (uint)SpectrumBandAnalyser.Bands;
        spectrum["threshold"] = (int)SpectrumBandAnalyser.ThresholdDb;
        spectrum["post-messages"] = true;
        spectrum["interval"] = (ulong)SpectrumBandAnalyser.IntervalNs;
        spectrum["message-magnitude"] = true;
        spectrum["message-phase"] = false;

        var sink = ElementFactory.Make("fakesink", "sink")!;
        sink["sync"] = false;
        sink["async"] = false;

        pipeline.Add(source, spectrum, sink);
        source.Link(spectrum);
        spectrum.Link(sink);
        pipeline.SetState(State.Playing);

        try
        {
            var blockBytes = SampleRate / 50 * PcmFormat.StereoFloat(SampleRate).BytesPerFrame;
            var pushed = 0L;
            for (var offset = 0; offset < pcm.Length; offset += blockBytes)
            {
                var take = Math.Min(blockBytes, pcm.Length - offset);
                using var buffer = new Buffer(pcm.AsSpan(offset, take).ToArray());
                buffer.Pts = (ulong)(pushed * 1_000_000_000L / SampleRate);
                pushed += take / PcmFormat.StereoFloat(SampleRate).BytesPerFrame;
                source.PushBuffer(buffer);
            }

            source.EndOfStream();

            var sets = new List<float[]>();
            var bus = pipeline.Bus!;
            while (bus.TimedPopFiltered(500 * 1_000_000UL, MessageType.Element | MessageType.Eos) is
                   { } message)
            {
                if (message.Type == MessageType.Eos)
                {
                    break;
                }

                if (message.Structure?.Name == "spectrum" && ParseMagnitudes(message.Structure.ToString()) is
                    { } levels)
                {
                    sets.Add(levels);
                }
            }

            bus.Release();
            return Average(sets);
        }
        finally
        {
            pipeline.SetState(State.Null);
            pipeline.Destroy();
        }
    }

    // The element reports its magnitudes in dB inside the message structure; the meter's 0–1 mapping of
    // them is what is being compared, so it is applied here exactly as the bridge used to apply it.
    private static float[]? ParseMagnitudes(string? structure)
    {
        var match = Regex.Match(structure ?? string.Empty, @"magnitude=\(float\)\{\s*([^}]+)\}");
        if (!match.Success)
        {
            return null;
        }

        var parts = match.Groups[1].Value
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        var levels = new float[SpectrumBandAnalyser.Bands];
        for (var band = 0; band < Math.Min(parts.Length, levels.Length); band++)
        {
            if (float.TryParse(parts[band], NumberStyles.Float, CultureInfo.InvariantCulture, out var db))
            {
                levels[band] = Math.Clamp((db + 80f) / 80f, 0f, 1f);
            }
        }

        return levels;
    }

    // One reading per band, over every interval either side produced: a single interval is one transform
    // window's worth of jitter, and the question here is the scale rather than the frame.
    private static float[] Average(IReadOnlyCollection<float[]> sets)
    {
        if (sets.Count == 0)
        {
            return [];
        }

        var averaged = new float[SpectrumBandAnalyser.Bands];
        for (var band = 0; band < averaged.Length; band++)
        {
            averaged[band] = sets.Sum(set => set[band]) / sets.Count;
        }

        return averaged;
    }

    private static bool SpectrumElementAvailable()
    {
        try
        {
            _ = new GStreamerRuntime(NullLogger<GStreamerRuntime>.Instance);
            return ElementFactory.Make("appsrc", "probe") is not null
                   && ElementFactory.Make("fakesink", "probe-sink") is not null
                   && ElementFactory.Make("spectrum", "probe-spectrum") is not null;
        }
        catch
        {
            return false;
        }
    }
}
