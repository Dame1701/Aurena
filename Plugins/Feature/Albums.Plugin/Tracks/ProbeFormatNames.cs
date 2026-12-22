// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Engine;

namespace Albums.Plugin.Tracks;

// The GStreamer caps names a Discoverer reports, turned into the short names the track-info dialog shows.
// Split out of AudioFileProbe so the naming — the half with no GStreamer in it — can be read and tested on
// its own. Container names live here; codec names come from AudioCodecCatalogue, shared with the transport
// strip's PipelineSourceFormat so a new codec is added once.
internal static class ProbeFormatNames
{
    internal static string Container(string capsName)
    {
        return capsName switch
        {
            "audio/ogg" => "OGG",
            "audio/flac" => "FLAC",
            "video/quicktime" => "M4A",
            "application/x-id3" => "MP3",
            "audio/mpeg" => "MP3",
            "audio/x-m4a" => "M4A",
            "audio/aac" => "AAC",
            "audio/x-matroska" => "MKA",
            "audio/x-aiff" => "AIFF",
            "audio/x-wavpack" => "WavPack",
            "audio/x-musepack" => "Musepack",
            // Not audio/x-ape: the APE typefinder emits an application/* name, which is what
            // avdemux_ape accepts on its sink pad.
            "application/x-ape" => "APE",
            // The container is audio/x-ttafile and the audio inside it is audio/x-tta — one letter apart in
            // meaning and eight in spelling. Measured; the obvious guess names the wrong one.
            "audio/x-ttafile" => "TTA",
            _ => capsName
        };
    }

    // layer and mpegVersion are the audio/mpeg caps fields, null when the structure carries neither.
    internal static string Codec(string capsName, int? layer, int? mpegVersion)
        => capsName == "audio/mpeg"
            ? MpegCodecName(layer, mpegVersion)
            : AudioCodecCatalogue.FromCapsName(capsName) ?? capsName;

    internal static bool CarriesBitDepth(string codec) => AudioCodecCatalogue.CarriesBitDepth(codec);

    // audio/mpeg is the whole MPEG family, and the name a listener knows the file by is the specific one.
    // A layer field means one of the classic layers (3 being MP3); without one it is AAC, which shares the
    // caps name and overlaps it on mpegversion — so the layer, not the version, is what separates them.
    private static string MpegCodecName(int? layer, int? mpegVersion)
    {
        if (layer is { } knownLayer)
        {
            return knownLayer switch
            {
                1 => "MP1",
                2 => "MP2",
                3 => "MP3",
                _ => "MPEG Audio"
            };
        }

        return mpegVersion >= 2 ? "AAC" : "MPEG Audio";
    }
}
