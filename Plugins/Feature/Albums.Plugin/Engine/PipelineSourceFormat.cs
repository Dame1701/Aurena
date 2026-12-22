// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Albums.Plugin.Engine;

// Turns what the playing pipeline reports about itself — the `audio-codec` tag it posts on its own bus, and
// the raw caps at playbin's audio-filter — into the source end of the transport's signal chain.
//
// Reading it from the pipeline that is already playing the file is the whole point: opening the same file a
// second time to ask a Discoverer instead put two more decode chains in the process at the moment playback
// was starting, for a readout worth none of that.
internal static class PipelineSourceFormat
{
    // audioCodecTag is GStreamer's own prose ("Free Lossless Audio Codec (FLAC)"), absent until the tag
    // message arrives — and, for a container of raw PCM, never posted at all, which is what containerFormatTag
    // covers. rawSampleFormat is the decoder's output format at the audio-filter ("S16LE"), which is the
    // file's own width for a format that stores one.
    internal static AudioSourceFormat? From(
        string? audioCodecTag, string? containerFormatTag, string? rawSampleFormat, int sampleRate,
        int channelCount)
    {
        // Nothing negotiated yet. A zeroed format would read as a 0 kHz file rather than as "not known
        // yet", and the transport draws what it is given.
        if (sampleRate <= 0 || channelCount <= 0)
        {
            return null;
        }

        var codec = CodecName(audioCodecTag);
        if (codec.Length == 0 && HoldsRawPcm(containerFormatTag))
        {
            codec = "PCM";
        }

        var bitDepth = AudioCodecCatalogue.CarriesBitDepth(codec) ? WidthOf(rawSampleFormat) : 0;

        return new AudioSourceFormat(codec, sampleRate, bitDepth, channelCount);
    }

    // GStreamer names a codec for a person reading a log, not for a strip 60 pixels wide. Use the name a
    // listener knows the file by, and fall back to the pipeline's own wording — which beats an empty chip for
    // anything exotic enough not to be listed.
    private static string CodecName(string? audioCodecTag)
    {
        if (string.IsNullOrWhiteSpace(audioCodecTag))
        {
            return string.Empty;
        }

        var named = audioCodecTag.Trim();
        return AudioCodecCatalogue.FromDescription(named) ?? named;
    }

    private static bool Mentions(string named, string token)
        => named.Contains(token, StringComparison.OrdinalIgnoreCase);

    // A container of raw PCM has nothing to decode, so no element posts an `audio-codec` tag for it and the
    // strip would sit empty — measured: aiffparse posts only `container-format`, where wavparse posts
    // "Uncompressed 16-bit PCM audio" and so needs none of this. Such a file's codec *is* PCM, which is what
    // a WAV already reads as. Only containers known to hold raw PCM count: the container tag is posted for
    // compressed files too (a WavPack file reports "APE tag" for its tag block), and reading one of those as
    // the codec would name the wrapper instead — and briefly, before the real codec tag arrived.
    private static bool HoldsRawPcm(string? containerFormatTag)
        => !string.IsNullOrWhiteSpace(containerFormatTag) && Mentions(containerFormatTag, "AIFF");

    // The width in a GStreamer raw audio format name: S16LE → 16, F32LE → 32, S24_32LE → 24 (24 real bits
    // carried in 32). The first run of digits is the one that says what the samples are.
    private static int WidthOf(string? rawSampleFormat)
    {
        if (string.IsNullOrWhiteSpace(rawSampleFormat))
        {
            return 0;
        }

        var start = -1;
        var end = 0;
        for (var i = 0; i < rawSampleFormat.Length; i++)
        {
            if (char.IsAsciiDigit(rawSampleFormat[i]))
            {
                start = start < 0 ? i : start;
                end = i + 1;
            }
            else if (start >= 0)
            {
                break;
            }
        }

        return start < 0 ? 0 : int.Parse(rawSampleFormat.AsSpan(start, end - start));
    }
}
