// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.GStreamer.Native;
using Microsoft.Extensions.Logging;
using SystemUri = System.Uri;

namespace Albums.Plugin.Tracks;

// The GStreamer adapter behind IAudioFileProbe. Reads what a file actually is — container, codec, bitrate, channels, rate and bit depth — by letting
// GStreamer's Discoverer open it, for the track info dialog, which asks about one file at a time because
// someone opened a dialog about it.
//
// Nothing on the playback path may use this. Discovery is a second decode pipeline over the file, and
// pointing it at a file that is already playing builds that pipeline at the same moment playback is
// building its own — see PipelineSourceFormat for where the transport's readout comes from instead.
//
// Synchronous and potentially slow — it opens and prerolls the file, and a network source can take the full
// timeout — so every caller runs it off its own thread.
internal sealed class AudioFileProbe(ILogger<AudioFileProbe> logger) : IAudioFileProbe
{
    public TrackFileInfo? Probe(string filePath)
    {
        try
        {
            var uri = ToUri(filePath);
            using var discoverer = GstDiscoverer.Create(TimeSpan.FromSeconds(5));
            using var info = discoverer.DiscoverUri(uri);

            if (info.Result != GstDiscovererResult.Ok)
            {
                return null;
            }

            // Every reference below is ours and released by its using. The structures are borrowed from their
            // caps, and GstStructure is a ref struct so it cannot be carried past the block that holds them.
            using var audioStream = info.FirstAudioStream();
            using var containerStream = info.FirstContainerStream();

            var container = string.Empty;
            using (var containerCaps = containerStream?.GetCaps())
            {
                if (containerCaps is not null && containerCaps.TryGetStructure(0, out var containerStructure))
                {
                    container = ProbeFormatNames.Container(containerStructure.Name);
                }
            }

            var codec = string.Empty;
            using (var audioCaps = audioStream?.GetCaps())
            {
                if (audioCaps is not null && audioCaps.TryGetStructure(0, out var audioStructure))
                {
                    codec = ProbeFormatNames.Codec(
                        audioStructure.Name,
                        audioStructure.TryGetInt("layer", out var layer) ? layer : null,
                        audioStructure.TryGetInt("mpegversion", out var mpegVersion) ? mpegVersion : null);
                }
            }

            var channels = audioStream?.Channels ?? 0;
            var sampleRate = audioStream?.SampleRate ?? 0;

            // Only formats that actually quantise samples have a bit depth. For a lossy stream GStreamer
            // reports its decoder's output width here (16), which reads as a property of the file and is
            // not one — the samples are reconstructed from a transform, not stored at a depth.
            var bitDepth = ProbeFormatNames.CarriesBitDepth(codec) ? (audioStream?.Depth ?? 0) : 0;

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
                    bitrateKbps = FileAverageBitrateKbps(filePath, info.Duration);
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
                bitDepth);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not inspect {Path}", filePath);
            return null;
        }
    }

    // The file's size spread over its duration. Used only where the stream reports no bitrate of its own.
    // An http(s) source has no file on disk to measure, so it reports none rather than throwing.
    internal static int FileAverageBitrateKbps(string filePath, ulong durationNanoseconds)
    {
        if (SystemUri.TryCreate(filePath, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
        {
            return 0;
        }

        var seconds = durationNanoseconds / (double)GstClock.Second;
        return (int)Math.Round(new FileInfo(filePath).Length * 8.0 / seconds / 1000.0);
    }

    // Local paths become file:// URIs; an http(s) enclosure (a podcast) is already one and must not be run
    // through GetFullPath, which would mangle it into a path under the working directory.
    private static string ToUri(string filePath)
        => SystemUri.TryCreate(filePath, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "file"
            ? uri.AbsoluteUri
            : new SystemUri(Path.GetFullPath(filePath)).AbsoluteUri;
}
