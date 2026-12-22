// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using static Aurena.Audio.MacCoreAudio;

namespace Aurena.Audio;

// Choosing which format to put the output stream in, given what it offers.
//
// This is the width half of bit-perfect output, and the half that was missing. A device's nominal rate and
// its physical format are separate properties: matching the rate stops the hardware resampling, and does
// nothing at all about a device configured to carry sixteen bits, which narrows every sample of a 24-bit
// file on the way to the converter. Nothing above can see it — the chain has already handed the samples
// over whole — so a mode that only matched the rate was making the wider claim on the narrower evidence.
//
// Kept apart from the platform call, like CoreAudioRates, so the one rule the promise turns on is testable
// without an audio device to run it against.
internal static class CoreAudioPhysicalFormats
{
    /// <summary>
    ///     The best format for a file of <paramref name="significantBits" /> at
    ///     <paramref name="sampleRate" />, or null when the stream offers nothing usable and is better left
    ///     as its owner had it.
    ///     <para>
    ///         <b>Never narrower than the file</b>, which is the whole point: a narrower format silently
    ///         throws bits away. Among those wide enough, the narrowest — a 24-bit file in a 32-bit
    ///         container is lossless but is still not what the file is, and this mode's business is to ask
    ///         the hardware for the file rather than for something roomier.
    ///     </para>
    ///     <para>
    ///         Where nothing is wide enough the widest on offer is returned rather than nothing. The mode
    ///         cannot be kept on that device and the readout says so, but getting as close as the hardware
    ///         allows is still better than leaving it wherever it happened to be — and the caller is the
    ///         one that reports the shortfall.
    ///     </para>
    /// </summary>
    internal static AudioStreamBasicDescription? Best(
        IReadOnlyList<AudioStreamRangedDescription> available,
        int sampleRate,
        int significantBits,
        uint channels)
    {
        AudioStreamBasicDescription? narrowestSufficient = null;
        AudioStreamBasicDescription? widest = null;

        foreach (var offered in available)
        {
            var format = offered.Format;

            // An encoded passthrough format is not somewhere to put decoded samples, whatever it claims to
            // be wide enough for; and the channel layout is the device's own, not ours to rearrange.
            if (format.FormatId != LinearPcm || format.ChannelsPerFrame != channels)
            {
                continue;
            }

            if (!CarriesRate(offered, sampleRate))
            {
                continue;
            }

            if (widest is null || IsBetter(format, widest.Value, preferNarrower: false))
            {
                widest = format;
            }

            if (format.BitsPerChannel < significantBits)
            {
                continue;
            }

            if (narrowestSufficient is null || IsBetter(format, narrowestSufficient.Value, preferNarrower: true))
            {
                narrowestSufficient = format;
            }
        }

        // The rate is named explicitly because a format drawn from a span carries none of its own, and one
        // written without a rate leaves the device to choose — which is the question we just answered.
        return (narrowestSufficient ?? widest) is { } chosen
            ? chosen with { SampleRate = sampleRate }
            : null;
    }

    /// <summary>
    ///     How many bits of an integer sample a format actually carries intact.
    ///     <para>
    ///         The container width for an integer format, and the <i>mantissa</i> for a float one: a
    ///         32-bit float holds integers exactly only to twenty-four bits, and a 64-bit one to
    ///         fifty-three. The distinction is not academic — a built-in Mac output offers nothing but
    ///         32-bit float, so counting the container would call every such device wide enough for
    ///         anything and quietly reinstate the claim this all exists to stop making.
    ///     </para>
    /// </summary>
    internal static int CarryingBits(AudioStreamBasicDescription format)
        => (format.FormatFlags & FormatFlagIsFloat) == 0
            ? (int)format.BitsPerChannel
            : format.BitsPerChannel switch
            {
                32 => 24,
                64 => 53,
                var other => (int)other
            };

    /// <summary>Whether this offer covers the rate wanted — a span that contains it, or a rate that is it.</summary>
    private static bool CarriesRate(AudioStreamRangedDescription offered, int sampleRate)
    {
        var (minimum, maximum) = (offered.MinimumSampleRate, offered.MaximumSampleRate);
        if (minimum > 0 && maximum >= minimum)
        {
            return sampleRate >= minimum - 0.5 && sampleRate <= maximum + 0.5;
        }

        // No span to go on — a device reporting only the format. Its own rate is then the only answer, and
        // a zero there means it does not carry one, which is not a match for anything.
        return offered.Format.SampleRate > 0 && Math.Abs(offered.Format.SampleRate - sampleRate) < 1.0;
    }

    /// <summary>
    ///     Whether <paramref name="candidate" /> beats <paramref name="incumbent" />, width first and then
    ///     on how the samples are carried: integer over float at the same width, because converters take
    ///     integers and a float format means the HAL converting on the way out — which is the stage this
    ///     mode exists to remove. A smaller frame settles the rest, preferring 24 packed into three bytes
    ///     over 24 padded into four.
    /// </summary>
    private static bool IsBetter(
        AudioStreamBasicDescription candidate, AudioStreamBasicDescription incumbent, bool preferNarrower)
    {
        if (candidate.BitsPerChannel != incumbent.BitsPerChannel)
        {
            return preferNarrower
                ? candidate.BitsPerChannel < incumbent.BitsPerChannel
                : candidate.BitsPerChannel > incumbent.BitsPerChannel;
        }

        var candidateIsInteger = (candidate.FormatFlags & FormatFlagIsFloat) == 0;
        if (candidateIsInteger != ((incumbent.FormatFlags & FormatFlagIsFloat) == 0))
        {
            return candidateIsInteger;
        }

        return candidate.BytesPerFrame < incumbent.BytesPerFrame;
    }
}
