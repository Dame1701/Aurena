// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Podcast.Plugin.Models;
using ReactiveUI;

namespace Podcast.Plugin.Detail;

public sealed class PodcastEpisodeViewModel : ReactiveObject
{
    public PodcastEpisodeViewModel(
        PodcastEpisode episode,
        Action<PodcastEpisodeViewModel> onPlay,
        Action<PodcastEpisodeViewModel> onTogglePlayed,
        Func<PodcastEpisodeViewModel, Task> onDownload)
    {
        Episode = episode;
        PlayCommand = ReactiveCommand.Create(() => onPlay(this));
        TogglePlayedCommand = ReactiveCommand.Create(() => onTogglePlayed(this));
        DownloadCommand = ReactiveCommand.CreateFromTask(() => onDownload(this));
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
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsDownloading
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ICommand PlayCommand { get; }

    public ICommand TogglePlayedCommand { get; }

    public ICommand DownloadCommand { get; }
}
