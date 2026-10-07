// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Tracks;

// The GStreamer caps names a Discoverer reports, turned into the short names the track-info dialog shows.
// Split out of AudioFileProbe so the naming — the half with no GStreamer in it — can be read and tested on
// its own, leaving the probe the part that needs a live Structure.
//
// These are caps names, and they are not the `audio-codec` prose PipelineSourceFormat matches on: two maps
// for one fact, because the transport strip and this dialog consume two different descriptions of it. Adding
// a format to one and forgetting the other is the easy mistake.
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
    {
        return capsName switch
        {
            "audio/x-flac" => "FLAC",
            "audio/mpeg" => MpegCodecName(layer, mpegVersion),
            "audio/x-vorbis" => "Vorbis",
            "audio/x-opus" => "Opus",
            "audio/x-aac" => "AAC",
            "audio/x-alac" => "ALAC",
            "audio/x-wma" => "WMA",
            // An AIFF holds raw PCM, and here it is the audio caps' own name — aiffparse is a parser, not a
            // decoder, so the Discoverer reports no separate container stream and audio/x-aiff is what
            // reaches this map. Measured; guessing gives the dialog "audio/x-aiff" and no bit depth.
            "audio/x-wav" or "audio/x-raw" or "audio/x-aiff" => "PCM",
            "audio/x-wavpack" => "WavPack",
            // gst-libav's parsers rename what they emit, so the codec name is not the container's.
            // AIFF has no entry: it decodes to audio/x-raw and reads as PCM, which is what it is.
            "audio/x-ffmpeg-parsed-ape" => "APE",
            "audio/x-ffmpeg-parsed-musepack" => "Musepack",
            // TTA is the exception to the line above: libav's demuxer leaves the audio caps as audio/x-tta
            // rather than renaming them, so this is the container name minus the "file".
            "audio/x-tta" => "TTA",
            _ => capsName
        };
    }

    // Only formats that actually quantise samples have a bit depth. For a lossy stream GStreamer reports its
    // decoder's output width here (16), which reads as a property of the file and is not one — the samples
    // are reconstructed from a transform, not stored at a depth. Musepack is the near miss: lossless-looking
    // company, but lossy, so its decoder's width is exactly the number this must not print.
    internal static bool CarriesBitDepth(string codec)
        => codec is "FLAC" or "ALAC" or "PCM" or "APE" or "WavPack" or "TTA";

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
