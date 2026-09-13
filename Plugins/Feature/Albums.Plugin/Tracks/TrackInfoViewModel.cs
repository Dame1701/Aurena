// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;
using Aurena.UI;
using ReactiveUI;
using Task = System.Threading.Tasks.Task;

namespace Albums.Plugin.Tracks;

internal class TrackInfoViewModel(TrackViewModel trackVm,
    string absoluteFilePath,
    TrackSidecar? sidecar,
    string albumName,
    string artistName)
    : ViewModelBase
{

    public string TrackDisplayName { get; } = trackVm.Track.Name ?? "Unknown";
    public string AlbumName { get; } = albumName;
    public string ArtistName { get; } = artistName;

    public TrackSidecar? Sidecar { get; } = sidecar;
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
            var result = await Task.Run(() => AudioFileProbe.Probe(absoluteFilePath));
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
}
