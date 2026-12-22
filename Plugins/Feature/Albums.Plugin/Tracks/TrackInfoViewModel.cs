// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Aurena.UI;
using ReactiveUI;
using Task = System.Threading.Tasks.Task;

namespace Albums.Plugin.Tracks;

internal class TrackInfoViewModel(
    string trackName,
    string absoluteFilePath,
    TrackSidecar? sidecar,
    string albumName,
    string artistName,
    IAudioFileProbe probe)
    : ViewModelBase
{
    private const string Placeholder = "—";

    public string TrackDisplayName { get; } = trackName;
    public string AlbumName { get; } = albumName;
    public string ArtistName { get; } = artistName;

    public TrackSidecar? Sidecar { get; } = sidecar;
    public bool HasSidecar => Sidecar is not null;

    public string SidecarTitle => OrDash(Sidecar?.Title);
    public string SidecarMbId => OrDash(Sidecar?.MbRecordingId);
    public string SidecarTrackNumber => Sidecar is not null ? Sidecar.TrackNumber.ToString() : Placeholder;
    public string SidecarDiscNumber => Sidecar is not null ? Sidecar.DiscNumber.ToString() : Placeholder;
    public string SidecarConfidence => Sidecar is not null ? $"{Sidecar.Confidence * 100:F0}%" : Placeholder;
    public string SidecarGenres => Sidecar?.Genres.Count > 0 ? string.Join(", ", Sidecar.Genres) : Placeholder;

    public string SidecarFingerprintedAt => Sidecar is not null
        ? Sidecar.FingerprintedAt.ToLocalTime().ToString("d MMM yyyy HH:mm")
        : Placeholder;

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

    public string FileContainer => OrDash(FileInfo?.Container);
    public string FileCodec => OrDash(FileInfo?.Codec);

    public string FileBitrate => FileInfo?.BitrateKbps > 0
        ? $"{(FileInfo.BitrateIsApproximate ? "~" : "")}{FileInfo.BitrateKbps} kbps"
        : Placeholder;

    public string FileSampleRate => FileInfo?.SampleRateHz > 0 ? $"{FileInfo.SampleRateHz:N0} Hz" : Placeholder;
    public string FileBitDepth => FileInfo?.BitDepth > 0 ? $"{FileInfo.BitDepth}-bit" : Placeholder;

    public string FileChannels => FileInfo is not null
        ? FileInfo.Channels switch
        {
            1 => "1 (Mono)",
            2 => "2 (Stereo)",
            6 => "6 (5.1)",
            8 => "8 (7.1)",
            _ => FileInfo.Channels.ToString()
        }
        : Placeholder;

    public async Task StartInspectionAsync()
    {
        try
        {
            var result = await Task.Run(() => probe.Probe(absoluteFilePath));
            FileInfo = result;
            InspectionFailed = result is null;
        }
        finally
        {
            IsInspecting = false;
        }
    }

    private static string OrDash(string? value) => string.IsNullOrEmpty(value) ? Placeholder : value;
}
