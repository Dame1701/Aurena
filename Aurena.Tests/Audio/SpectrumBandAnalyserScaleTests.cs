// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Globalization;
using System.Text.RegularExpressions;
using Aurena.Audio;
using Aurena.Audio.GStreamer;
using Aurena.Audio.GStreamer.Native;
using Aurena.Audio.Pcm;
using Aurena.Core;
using Microsoft.Extensions.Logging.Abstractions;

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
    // a bus watch: the messages are the point, and polling needs no main loop to be running.
    private static float[] LevelsFromSpectrumElement(byte[] pcm)
    {
        var format = PcmFormat.StereoFloat(SampleRate);
        using var pipeline = GstPipeline.Parse(
            $"appsrc name=src format=time caps=\"{format.ToCaps()}\" "
            + $"! spectrum bands={SpectrumBandAnalyser.Bands} threshold={(int)SpectrumBandAnalyser.ThresholdDb} "
            + $"post-messages=true interval={SpectrumBandAnalyser.IntervalNs} message-magnitude=true message-phase=false "
            + "! fakesink sync=false async=false");
        var source = new GstAppSrc(pipeline.Get("src")!);
        pipeline.SetState(GstState.Playing);

        var blockBytes = SampleRate / 50 * format.BytesPerFrame;
        var pushed = 0L;
        for (var offset = 0; offset < pcm.Length; offset += blockBytes)
        {
            var take = Math.Min(blockBytes, pcm.Length - offset);
            var frames = take / format.BytesPerFrame;
            source.PushBuffer(pcm.AsSpan(offset, take), (ulong)(pushed * (long)GstClock.Second / SampleRate),
                (ulong)(frames * (long)GstClock.Second / SampleRate), discont: false);
            pushed += frames;
        }

        source.EndOfStream();

        var sets = new List<float[]>();
        while (pipeline.Bus.TimedPop(TimeSpan.FromMilliseconds(500), GstMessageType.Element | GstMessageType.Eos) is
               { } message)
        {
            using (message)
            {
                if (message.Type == GstMessageType.Eos)
                {
                    break;
                }

                if (message.StructureText() is { } text && text.StartsWith("spectrum", StringComparison.Ordinal)
                    && ParseMagnitudes(text) is { } levels)
                {
                    sets.Add(levels);
                }
            }
        }

        return Average(sets);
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
            return GstElement.IsAvailable("appsrc")
                   && GstElement.IsAvailable("fakesink")
                   && GstElement.IsAvailable("spectrum");
        }
        catch
        {
            return false;
        }
    }
}
