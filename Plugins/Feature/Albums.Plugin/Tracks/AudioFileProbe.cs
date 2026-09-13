// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Gst;
using Gst.PbUtils;
using GstConstants = Gst.Constants;
using SystemUri = System.Uri;

namespace Albums.Plugin.Tracks;

// Reads what a file actually is — container, codec, bitrate, channels, rate and bit depth — by letting
// GStreamer's Discoverer open it. Shared because two very different callers need the same truth: the track
// info dialog shows it, and the engine reports it as the source end of the transport's signal chain (the
// decoded stream reaching the bus has already been converted to the bus's float, so by then the file's own
// depth is gone and this is the only place it survives).
//
// Synchronous and potentially slow — it opens and prerolls the file, and a network source can take the full
// timeout — so every caller runs it off its own thread.
internal static class AudioFileProbe
{
    internal static TrackFileInfo? Probe(string filePath)
    {
        try
        {
            var uri = ToUri(filePath);
            using var discoverer = new Discoverer(5 * GstConstants.SECOND);
            var info = discoverer.DiscoverUri(uri);

            if (info is null || info.Result != DiscovererResult.Ok)
            {
                return null;
            }

            var audioStream = info.AudioStreams?.OfType<DiscovererAudioInfo>().FirstOrDefault();

            var container = string.Empty;
            var containerStream = info.ContainerStreams?.OfType<DiscovererContainerInfo>().FirstOrDefault();
            if (containerStream?.Caps?.GetStructure(0) is { } containerStructure)
            {
                container = FormatContainer(containerStructure.Name);
            }

            var codec = string.Empty;
            if (audioStream?.Caps?.GetStructure(0) is { } audioStructure)
            {
                codec = FormatCodec(audioStructure);
            }

            var channels = (int)(audioStream?.Channels ?? 0u);
            var sampleRate = (int)(audioStream?.SampleRate ?? 0u);

            // Only formats that actually quantise samples have a bit depth. For a lossy stream GStreamer
            // reports its decoder's output width here (16), which reads as a property of the file and is
            // not one — the samples are reconstructed from a transform, not stored at a depth.
            var bitDepth = CarriesBitDepth(codec) ? (int)(audioStream?.Depth ?? 0u) : 0;

            var bitrateKbps = (int)((audioStream?.Bitrate ?? 0u) / 1000);
            if (bitrateKbps == 0)
            {
                bitrateKbps = (int)((audioStream?.MaxBitrate ?? 0u) / 1000);
            }

            // GStreamer reports no nominal bitrate for lossless/uncompressed formats. PCM is exact
            // from its stream params; everything else falls back to an approximate file-average.
            var bitrateIsApproximate = false;
            if (bitrateKbps == 0)
            {
                if (codec == "PCM" && bitDepth > 0 && sampleRate > 0 && channels > 0)
                {
                    bitrateKbps = sampleRate * channels * bitDepth / 1000;
                }
                else if (info.Duration > 0)
                {
                    var seconds = info.Duration / (double)GstConstants.SECOND;
                    bitrateKbps = (int)Math.Round(new FileInfo(filePath).Length * 8.0 / seconds / 1000.0);
                    bitrateIsApproximate = bitrateKbps > 0;
                }
            }

            return new TrackFileInfo(
                container,
                codec,
                bitrateKbps,
                bitrateIsApproximate,
                channels,
                sampleRate,
                bitDepth,
                TimeSpan.FromSeconds(info.Duration / (double)GstConstants.SECOND));
        }
        catch
        {
            return null;
        }
    }

    private static string FormatContainer(string name)
    {
        return name switch
        {
            "audio/ogg" => "OGG",
            "audio/flac" => "FLAC",
            "video/quicktime" => "M4A",
            "application/x-id3" => "MP3",
            "audio/mpeg" => "MP3",
            "audio/x-m4a" => "M4A",
            "audio/aac" => "AAC",
            "audio/x-matroska" => "MKA",
            _ => name
        };
    }

    private static bool CarriesBitDepth(string codec)
        => codec is "FLAC" or "ALAC" or "PCM";

    private static string FormatCodec(Structure structure)
    {
        return structure.Name switch
        {
            "audio/x-flac" => "FLAC",
            "audio/mpeg" => MpegCodecName(structure),
            "audio/x-vorbis" => "Vorbis",
            "audio/x-opus" => "Opus",
            "audio/x-aac" => "AAC",
            "audio/x-alac" => "ALAC",
            "audio/x-wma" => "WMA",
            "audio/x-wav" or "audio/x-raw" => "PCM",
            _ => structure.Name
        };
    }

    // audio/mpeg is the whole MPEG family, and the name a listener knows the file by is the specific one.
    // A layer field means one of the classic layers (3 being MP3); without one it is AAC, which shares the
    // caps name and overlaps it on mpegversion — so the layer, not the version, is what separates them.
    private static string MpegCodecName(Structure structure)
    {
        if (structure.GetInt("layer", out var layer))
        {
            return layer switch
            {
                1 => "MP1",
                2 => "MP2",
                3 => "MP3",
                _ => "MPEG Audio"
            };
        }

        return structure.GetInt("mpegversion", out var version) && version >= 2 ? "AAC" : "MPEG Audio";
    }

    // Local paths become file:// URIs; an http(s) enclosure (a podcast) is already one and must not be run
    // through GetFullPath, which would mangle it into a path under the working directory.
    private static string ToUri(string filePath)
        => SystemUri.TryCreate(filePath, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "file"
            ? uri.AbsoluteUri
            : new SystemUri(Path.GetFullPath(filePath)).AbsoluteUri;
}
