// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI;
using System.Windows.Input;
using Podcast.Plugin.Data.Models;
using ReactiveUI;

namespace Podcast.Plugin.Episodes;

internal sealed class PodcastEpisodeViewModel : ViewModelBase
{
    private CancellationTokenSource? _downloadCts;

    public PodcastEpisodeViewModel(
        PodcastEpisode episode,
        Action<PodcastEpisodeViewModel> onTogglePlayed,
        Func<PodcastEpisodeViewModel, Task> onDownload)
    {
        Episode = episode;
        TogglePlayedCommand = ReactiveCommand.Create(() => onTogglePlayed(this));
        DownloadCommand = ReactiveCommand.CreateFromTask(() => onDownload(this));
        CancelDownloadCommand = ReactiveCommand.Create(() => _downloadCts?.Cancel());
    }

    public PodcastEpisode Episode { get; }

    public string Name => Episode.Name;

    public string PublishedText => Episode.PublishedAt == default
        ? string.Empty
        : Episode.PublishedAt.LocalDateTime.ToString("d MMM yyyy");

    public string DurationText => Episode.Duration == TimeSpan.Zero
        ? string.Empty
        : Episode.Duration.ToString(Episode.Duration.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss");

    public double ResumeSeconds { get; set; }

    public bool Played
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public double Progress
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsDownloaded
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(CanDownload));
        }
    }

    public bool IsDownloading
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(CanDownload));
        }
    }

    public double DownloadProgress
    {
        get;
        internal set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool CanDownload => !IsDownloaded && !IsDownloading;

    public ICommand TogglePlayedCommand { get; }

    public ICommand DownloadCommand { get; }

    public ICommand CancelDownloadCommand { get; }

    public void BeginDownload(CancellationTokenSource cts)
    {
        _downloadCts = cts;
        DownloadProgress = 0;
        IsDownloading = true;
    }

    public void EndDownload()
    {
        IsDownloading = false;
        _downloadCts = null;
    }
}