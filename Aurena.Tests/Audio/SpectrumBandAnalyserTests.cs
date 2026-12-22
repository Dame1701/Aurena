// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.Pcm;
using Aurena.Core;

namespace Aurena.Tests.Audio;

// The VU meter's numbers, with no pipeline anywhere near them. The analyser is a function from PCM and a
// PcmFormat to ten levels, so everything about it that matters — which band a tone lands in, what silence
// reads as, that every width the bus can carry is read at the same scale — is answerable here, in
// microseconds, on a machine with no GStreamer at all.
//
// What is NOT answerable here is whether those numbers match the spectrum element this replaced; that
// needs both of them running, and lives in SpectrumBandAnalyserScaleTests.
public class SpectrumBandAnalyserTests
{
    private const int SampleRate = 44100;

    // Each band spans rate / 18 Hz (see the analyser on why the bands are linear), so these sit mid-band.
    private static readonly double Band1Hz = SampleRate / 18d;
    private static readonly double Band4Hz = 4 * SampleRate / 18d;

    [Fact]
    public void Silence_reads_as_nothing_in_every_band()
    {
        var levels = Analyse(PcmFormat.StereoFloat(SampleRate), _ => 0d);

        Assert.All(levels, level => Assert.Equal(0f, level));
    }

    [Fact]
    public void A_tone_lands_in_the_band_that_contains_it()
    {
        var levels = Analyse(PcmFormat.StereoFloat(SampleRate), t => Math.Sin(2 * Math.PI * Band4Hz * t));

        var loudest = Array.IndexOf([.. levels], levels.Max());
        Assert.Equal(4, loudest);
    }

    [Fact]
    public void Moving_the_tone_moves_the_band()
    {
        var low = Analyse(PcmFormat.StereoFloat(SampleRate), t => Math.Sin(2 * Math.PI * Band1Hz * t));
        var high = Analyse(PcmFormat.StereoFloat(SampleRate), t => Math.Sin(2 * Math.PI * Band4Hz * t));

        Assert.True(
            low[1] > low[4] && high[4] > high[1],
            $"A 1 kHz-ish tone read {low[1]:F3} in band 1 and {low[4]:F3} in band 4, and a tone four bands "
            + $"up read {high[1]:F3} and {high[4]:F3}. The analyser is not resolving frequency at all — a "
            + "meter whose bars all move together is a level meter with nine spare bars.");
    }

    [Fact]
    public void A_quieter_tone_reads_lower_than_a_loud_one()
    {
        var loud = Analyse(PcmFormat.StereoFloat(SampleRate), t => Math.Sin(2 * Math.PI * Band4Hz * t));
        var quiet = Analyse(
            PcmFormat.StereoFloat(SampleRate), t => 0.01d * Math.Sin(2 * Math.PI * Band4Hz * t));

        // −40 dB of attenuation is half the 80 dB the level scale spans, so the band should fall by
        // roughly half of full deflection. Loose bounds: this pins the scale's slope, not its decimals.
        var fall = loud[4] - quiet[4];
        Assert.InRange(fall, 0.4d, 0.6d);
    }

    [Fact]
    public void Full_scale_reads_at_the_top_of_the_scale()
    {
        // A full-scale tone must not exceed 1, or the bars clip against the top of the meter and every
        // loud passage looks identical.
        var levels = Analyse(PcmFormat.StereoFloat(SampleRate), t => Math.Sin(2 * Math.PI * Band4Hz * t));

        Assert.All(levels, level => Assert.InRange(level, 0f, 1f));
        Assert.InRange(levels[4], 0.8f, 1f);
    }

    [Theory]
    [InlineData(PcmSampleFormat.S16Le)]
    [InlineData(PcmSampleFormat.S24Le)]
    [InlineData(PcmSampleFormat.S24_32Le)]
    [InlineData(PcmSampleFormat.S32Le)]
    [InlineData(PcmSampleFormat.F32Le)]
    [InlineData(PcmSampleFormat.F64Le)]
    public void Every_width_the_bus_can_carry_reads_at_the_same_scale(PcmSampleFormat sampleFormat)
    {
        // The whole reason for moving the analysis out of the chain. The element's pad template left
        // S24_32LE out, so 24-bit FLAC had no meter at all; a reader that decodes the bytes itself has no
        // opinion about which widths are worth supporting.
        var reference = Analyse(
            PcmFormat.StereoFloat(SampleRate), t => 0.5d * Math.Sin(2 * Math.PI * Band4Hz * t));
        var levels = Analyse(
            new PcmFormat(SampleRate, 2, sampleFormat), t => 0.5d * Math.Sin(2 * Math.PI * Band4Hz * t));

        for (var band = 0; band < levels.Length; band++)
        {
            Assert.True(
                Math.Abs(levels[band] - reference[band]) <= 0.02f,
                $"Band {band} read {levels[band]:F3} in {sampleFormat} against {reference[band]:F3} in "
                + "F32LE for the same tone. Every width has to normalise to the same ±1, or the meter "
                + "jumps when the library crosses from one to another.");
        }
    }

    [Fact]
    public void A_mono_stream_reads_the_same_as_the_stereo_it_would_be_mixed_from()
    {
        var mono = Analyse(
            new PcmFormat(SampleRate, 1, PcmSampleFormat.F32Le),
            t => 0.5d * Math.Sin(2 * Math.PI * Band4Hz * t));
        var stereo = Analyse(
            PcmFormat.StereoFloat(SampleRate), t => 0.5d * Math.Sin(2 * Math.PI * Band4Hz * t));

        for (var band = 0; band < mono.Length; band++)
        {
            Assert.Equal(stereo[band], mono[band], 0.01f);
        }
    }

    [Fact]
    public void Levels_arrive_about_thirty_times_a_second()
    {
        // The interval is a contract with the meter: the bars decay between sets, so a rate that drifted
        // would change how the meter looks without anything in the drawing code moving.
        var analyser = new SpectrumBandAnalyser(PcmFormat.StereoFloat(SampleRate));
        var intervals = 0;
        foreach (var block in Blocks(PcmFormat.StereoFloat(SampleRate), TimeSpan.FromSeconds(1), _ => 0.1d))
        {
            if (analyser.Append(block))
            {
                intervals++;
            }
        }

        Assert.InRange(intervals, 29, 31);
    }

    [Fact]
    public void A_buffer_that_ends_mid_frame_does_not_shift_the_channels()
    {
        // appsrc pushes whatever it is given, and a provider's block boundary is under no obligation to
        // land on a frame. Carrying the tail matters more than it sounds: half a frame absorbed as a whole
        // one swaps left and right for the rest of the track, and the meter would go on looking plausible.
        var format = PcmFormat.StereoFloat(SampleRate);
        double Tone(double t) => 0.5d * Math.Sin(2 * Math.PI * Band4Hz * t);

        var whole = new SpectrumBandAnalyser(format);
        var split = new SpectrumBandAnalyser(format);
        float[] wholeLevels = [];
        float[] splitLevels = [];

        foreach (var block in Blocks(format, TimeSpan.FromMilliseconds(200), Tone))
        {
            if (whole.Append(block))
            {
                wholeLevels = [.. whole.Levels];
            }

            // The same bytes, handed over in pieces that cut frames in half.
            var cut = block.Length / 2 + 1;
            var ragged = split.Append(block.AsSpan(0, cut)) | split.Append(block.AsSpan(cut));
            if (ragged)
            {
                splitLevels = [.. split.Levels];
            }
        }

        Assert.NotEmpty(wholeLevels);
        Assert.Equal(wholeLevels, splitLevels);
    }

    // Runs 200 ms of a generated waveform through a fresh analyser and hands back the last completed set.
    private static float[] Analyse(PcmFormat format, Func<double, double> waveform)
    {
        var analyser = new SpectrumBandAnalyser(format);
        foreach (var block in Blocks(format, TimeSpan.FromMilliseconds(200), waveform))
        {
            analyser.Append(block);
        }

        return [.. analyser.Levels];
    }

    // The waveform, sampled at the format's rate and encoded in its own width, in 10 ms blocks — as a
    // provider would hand it over.
    private static IEnumerable<byte[]> Blocks(PcmFormat format, TimeSpan duration, Func<double, double> waveform)
    {
        var totalFrames = (int)(duration.TotalSeconds * format.SampleRate);
        var framesPerBlock = format.SampleRate / 100;

        for (var start = 0; start < totalFrames; start += framesPerBlock)
        {
            var frames = Math.Min(framesPerBlock, totalFrames - start);
            var block = new byte[frames * format.BytesPerFrame];
            for (var frame = 0; frame < frames; frame++)
            {
                var value = waveform((double)(start + frame) / format.SampleRate);
                for (var channel = 0; channel < format.ChannelCount; channel++)
                {
                    Encode(
                        value, format.SampleFormat,
                        block.AsSpan((frame * format.ChannelCount + channel) * format.BytesPerSample));
                }
            }

            yield return block;
        }
    }

    private static void Encode(double value, PcmSampleFormat format, Span<byte> destination)
    {
        switch (format)
        {
            case PcmSampleFormat.S16Le:
                System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(
                    destination, (short)Math.Round(value * 32767d));
                break;
            case PcmSampleFormat.S24Le:
                var packed = (int)Math.Round(value * 8388607d);
                destination[0] = (byte)packed;
                destination[1] = (byte)(packed >> 8);
                destination[2] = (byte)(packed >> 16);
                break;
            case PcmSampleFormat.S24_32Le:
                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(
                    destination, (int)Math.Round(value * 8388607d));
                break;
            case PcmSampleFormat.S32Le:
                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(
                    destination, (int)Math.Round(value * 2147483647d));
                break;
            case PcmSampleFormat.F32Le:
                System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(destination, (float)value);
                break;
            case PcmSampleFormat.F64Le:
                System.Buffers.Binary.BinaryPrimitives.WriteDoubleLittleEndian(destination, value);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown PCM sample format");
        }
    }
}
