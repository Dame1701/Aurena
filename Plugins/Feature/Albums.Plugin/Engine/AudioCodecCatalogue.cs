// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Engine;

// The one list of codecs Aurena names for a listener. GStreamer describes the same codec two ways -- a caps
// name on a Discoverer's stream (the track info dialog) and `audio-codec` tag prose on the playing pipeline
// (the transport strip) -- so each entry carries both spellings, and a new format is added in one place.
internal static class AudioCodecCatalogue
{
    // Order matters for the prose match: most specific first, so "MP3" is tried before the broader "AAC".
    private static readonly Codec[] Codecs =
    [
        new("FLAC", true, ["audio/x-flac"], ["FLAC"]),
        new("ALAC", true, ["audio/x-alac"], ["ALAC", "Apple Lossless"]),
        // audio/mpeg is shared by the MPEG family; the probe decides which from its layer field.
        new("MP3", false, [], ["MP3", "Layer 3"]),
        new("MP2", false, [], ["MP2", "Layer 2"]),
        new("MP1", false, [], ["MP1", "Layer 1"]),
        new("AAC", false, ["audio/x-aac"], ["AAC"]),
        new("Vorbis", false, ["audio/x-vorbis"], ["Vorbis"]),
        new("Opus", false, ["audio/x-opus"], ["Opus"]),
        // An AIFF holds raw PCM and, as aiffparse is a parser rather than a decoder, its audio caps keep the
        // container's name -- so audio/x-aiff is a PCM codec here.
        new("PCM", true, ["audio/x-wav", "audio/x-raw", "audio/x-aiff"], ["PCM", "Uncompressed"]),
        new("WMA", false, ["audio/x-wma"], ["WMA", "Windows Media"]),
        // "Monkey" rather than "Monkey's Audio" so the apostrophe GStreamer happens to emit -- straight or
        // typographic -- cannot decide whether an APE file names its codec. gst-libav renames the caps of
        // APE and Musepack; TTA's demuxer leaves audio/x-tta as it found it.
        new("APE", true, ["audio/x-ffmpeg-parsed-ape"], ["Monkey"]),
        new("WavPack", true, ["audio/x-wavpack"], ["WavPack"]),
        // Musepack is the near miss for bit depth: lossless-looking company, but lossy, so its decoder's
        // output width is exactly the number that must not be shown.
        new("Musepack", false, ["audio/x-ffmpeg-parsed-musepack"], ["Musepack"]),
        new("TTA", true, ["audio/x-tta"], ["True Audio", "TTA"])
    ];

    // The codec a Discoverer's audio caps name, or null for one not listed. audio/mpeg is not here: it needs
    // the layer and version, which only the probe can read.
    internal static string? FromCapsName(string capsName)
        => Codecs.FirstOrDefault(c => c.CapsNames.Contains(capsName))?.Name;

    // The codec an `audio-codec` tag's prose mentions, or null for wording not listed.
    internal static string? FromDescription(string description)
        => Codecs.FirstOrDefault(c => c.Descriptions.Any(
            token => description.Contains(token, StringComparison.OrdinalIgnoreCase)))?.Name;

    // Only formats that actually quantise samples have a bit depth. For a lossy stream the decoder still hands
    // over samples of some width, but that width is the decoder's choice, not a property of the file.
    internal static bool CarriesBitDepth(string codecName)
        => Codecs.Any(c => c.CarriesBitDepth && c.Name == codecName);

    private sealed record Codec(string Name, bool CarriesBitDepth, string[] CapsNames, string[] Descriptions);
}
