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
// GStreamer's Discoverer open it, for the track info dialog, which asks about one file at a time because
// someone opened a dialog about it.
//
// Nothing on the playback path may use this. Discovery is a second decode pipeline over the file, and
// pointing it at a file that is already playing builds that pipeline at the same moment playback is
// building its own — see PipelineSourceFormat for where the transport's readout comes from instead.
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
            using var info = discoverer.DiscoverUri(uri);

            if (info is null || info.Result != DiscovererResult.Ok)
            {
                return null;
            }

            var audioStream = info.AudioStreams?.OfType<DiscovererAudioInfo>().FirstOrDefault();

            // Caps arrive transfer-full — that reference is ours — while the structure read out of them is
            // borrowed and stays valid only as long as the caps do. Released here rather than dropped on the
            // floor: an unreachable wrapper is released only when a finalizer runs, and gstreamer-sharp then
            // defers the unref onto the GLib loop on a 50 ms timeout, so the reference is held for an
            // unbounded time by a probe that may run per dialog open.
            //
            // The structure survives that either way here — measured: the caps sit at refcount 2, the stream
            // info owning the other, so our reference is never the last one. That is what makes this a leak
            // rather than a use-after-free. Keep every read inside the using block regardless: where the
            // wrapper does hold the only reference (Pad.CurrentCaps across a renegotiation, say) the same
            // shape frees the caps under a structure still being read.
            var container = string.Empty;
            var containerStream = info.ContainerStreams?.OfType<DiscovererContainerInfo>().FirstOrDefault();
            using (var containerCaps = containerStream?.Caps)
            {
                if (containerCaps?.GetStructure(0) is { } containerStructure)
                {
                    container = FormatContainer(containerStructure.Name);
                }
            }

            var codec = string.Empty;
            using (var audioCaps = audioStream?.Caps)
            {
                if (audioCaps?.GetStructure(0) is { } audioStructure)
                {
                    codec = FormatCodec(audioStructure);
                }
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
