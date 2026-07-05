// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Models;
using Aurena.UI;
using Gst.PbUtils;
using ReactiveUI;
using GstConstants = Gst.Constants;
using SystemUri = System.Uri;
using Task = System.Threading.Tasks.Task;

namespace Album.Plugin.Tracks;

internal class TrackInfoViewModel : ViewModelBase
{
    private readonly string _filePath;

    public TrackInfoViewModel(TrackViewModel trackVm, string absoluteFilePath, TrackSidecar? sidecar, string albumName,
        string artistName)
    {
        _filePath = absoluteFilePath;
        TrackDisplayName = trackVm.Track.Name ?? "Unknown";
        AlbumName = albumName;
        ArtistName = artistName;
        Sidecar = sidecar;
    }

    public string TrackDisplayName { get; }
    public string AlbumName { get; }
    public string ArtistName { get; }

    public TrackSidecar? Sidecar { get; }
    public bool HasSidecar => Sidecar is not null;

    public string SidecarTitle => Sidecar?.Title?.Length > 0 ? Sidecar.Title : "—";
    public string SidecarMbId => Sidecar?.MbRecordingId?.Length > 0 ? Sidecar.MbRecordingId : "—";
    public string SidecarTrackNumber => Sidecar is not null ? Sidecar.TrackNumber.ToString() : "—";
    public string SidecarDiscNumber => Sidecar is not null ? Sidecar.DiscNumber.ToString() : "—";
    public string SidecarConfidence => Sidecar is not null ? $"{Sidecar.Confidence * 100:F0}%" : "—";
    public string SidecarGenres => Sidecar?.Genres.Count > 0 ? string.Join(", ", Sidecar.Genres) : "—";

    public string SidecarFingerprintedAt => Sidecar is not null
        ? Sidecar.FingerprintedAt.ToLocalTime().ToString("d MMM yyyy HH:mm")
        : "—";

    public bool IsInspecting
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    public bool InspectionFailed
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public TrackFileInfo? FileInfo
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(FileContainer));
            this.RaisePropertyChanged(nameof(FileCodec));
            this.RaisePropertyChanged(nameof(FileBitrate));
            this.RaisePropertyChanged(nameof(FileChannels));
            this.RaisePropertyChanged(nameof(FileSampleRate));
            this.RaisePropertyChanged(nameof(FileBitDepth));
        }
    }

    public string FileContainer => FileInfo?.Container is { Length: > 0 } c ? c : "—";
    public string FileCodec => FileInfo?.Codec is { Length: > 0 } c ? c : "—";

    public string FileBitrate => FileInfo?.BitrateKbps > 0
        ? $"{(FileInfo.BitrateIsApproximate ? "~" : "")}{FileInfo.BitrateKbps} kbps"
        : "—";

    public string FileSampleRate => FileInfo?.SampleRateHz > 0 ? $"{FileInfo.SampleRateHz:N0} Hz" : "—";
    public string FileBitDepth => FileInfo?.BitDepth > 0 ? $"{FileInfo.BitDepth}-bit" : "—";

    public string FileChannels => FileInfo is not null
        ? FileInfo.Channels switch
        {
            1 => "1 (Mono)",
            2 => "2 (Stereo)",
            6 => "6 (5.1)",
            8 => "8 (7.1)",
            _ => FileInfo.Channels.ToString()
        }
        : "—";

    public async Task StartInspectionAsync()
    {
        try
        {
            var result = await Task.Run(() => ProbeFile(_filePath));
            FileInfo = result;
            InspectionFailed = result is null;
        }
        catch
        {
            InspectionFailed = true;
        }
        finally
        {
            IsInspecting = false;
        }
    }

    private static TrackFileInfo? ProbeFile(string filePath)
    {
        try
        {
            var uri = new SystemUri(Path.GetFullPath(filePath)).AbsoluteUri;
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
                codec = FormatCodec(audioStructure.Name);
            }

            var channels = (int)(audioStream?.Channels ?? 0u);
            var sampleRate = (int)(audioStream?.SampleRate ?? 0u);
            var bitDepth = (int)(audioStream?.Depth ?? 0u);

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

    private static string FormatCodec(string name)
    {
        return name switch
        {
            "audio/x-flac" => "FLAC",
            "audio/mpeg" => "MPEG Audio",
            "audio/x-vorbis" => "Vorbis",
            "audio/x-opus" => "Opus",
            "audio/x-aac" => "AAC",
            "audio/x-alac" => "ALAC",
            "audio/x-wma" => "WMA",
            "audio/x-wav" or "audio/x-raw" => "PCM",
            _ => name
        };
    }
}