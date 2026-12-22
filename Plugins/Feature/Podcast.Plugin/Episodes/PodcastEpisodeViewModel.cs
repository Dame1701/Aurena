// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Globalization;
using System.Windows.Input;
using Aurena.UI;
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

    // Set by the details VM once per feed: true when this show numbers its episode titles, in which case
    // those numbers win over <itunes:episode> (see EpisodeTitleNumber for why the tag can't be trusted
    // alone). A show that numbers its titles but leaves one unnumbered means it — that item is a bonus
    // or trailer, and a dash is the honest answer rather than the tag's running count.
    public bool FeedNumbersTitles { get; init; }

    // The episode's number, or a dash when it has none — the column keeps its width either way so titles
    // stay aligned down the list whether or not a given episode is numbered. Invariant formatting keeps a
    // half-episode reading as "97.5" rather than "97,5" in a comma-decimal locale.
    public string EpisodeNumberText =>
        (FeedNumbersTitles ? EpisodeTitleNumber.Parse(Episode.Name) : Episode.EpisodeNumber)
        ?.ToString("0.##", CultureInfo.InvariantCulture) ?? "--";

    // The line under the title. The season lives here rather than in the number column: it is near-constant
    // within a feed, so "S2" on every row said little while widening the number column — shared by every
    // media list — by a character for it. As words beside the date it reads as the context it is.
    public string MetadataText
    {
        get
        {
            var season = Episode.SeasonNumber is { } number
                ? $"Season {number.ToString(CultureInfo.CurrentCulture)}"
                : null;
            var published = Episode.PublishedAt == default
                ? null
                : Episode.PublishedAt.LocalDateTime.ToString("d MMM yyyy");

            return (season, published) switch
            {
                (not null, not null) => $"{season} · {published}",
                (not null, null) => season,
                (null, not null) => published,
                _ => string.Empty
            };
        }
    }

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