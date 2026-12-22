// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Windows.Input;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.UI;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Podcast.Plugin.Artwork;
using Podcast.Plugin.Data.Models;
using Podcast.Plugin.Data.Repository;
using Podcast.Plugin.Download;
using Podcast.Plugin.Events;
using Podcast.Plugin.Podcasts;
using ReactiveUI;

namespace Podcast.Plugin.Episodes;

internal sealed class PodcastDetailsViewModel : ViewModelBase, IPluginDetailsViewModel
{
    private const double PlayedThresholdPercent = 98.0;
    private static readonly TimeSpan SaveInterval = TimeSpan.FromSeconds(10);
    private readonly IPodcastArtworkCache _artworkCache;
    private readonly IAudioPlayService _audioPlayService;
    private readonly IEpisodeDownloadService _downloadService;

    private readonly Dictionary<TrackId, PodcastEpisodeViewModel> _episodesByTrackId = new();
    private readonly Dictionary<TrackId, DateTime> _lastSaved = new();
    private readonly ILogger<PodcastDetailsViewModel> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;

    // Listen-state saves are fire-and-forget from frequent position ticks, each on its own DI scope. Chaining
    // them onto a single serial tail (guarded by _saveLock) keeps them committing in submission order, so a
    // newer position can't be clobbered by a stale save that happened to open its scope first (F7).
    private readonly object _saveLock = new();

    private readonly IServiceScopeFactory _scopeFactory;

    private PodcastFeed? _feed;
    private (TrackId Track, double Seconds)? _pendingResume;
    private MediaPoolId? _reassignTargetPoolId;
    private Task _saveTail = Task.CompletedTask;

    public PodcastDetailsViewModel(
        IServiceScopeFactory scopeFactory,
        IMemoryMessageBus messageBus,
        IAudioPlayService audioPlayService,
        IEpisodeDownloadService downloadService,
        IPodcastArtworkCache artworkCache,
        IMediaPoolService mediaPoolService,
        IDispatcher dispatcher,
        ILogger<PodcastDetailsViewModel> logger)
        : base(dispatcher)
    {
        _scopeFactory = scopeFactory;
        _messageBus = messageBus;
        _audioPlayService = audioPlayService;
        _downloadService = downloadService;
        _artworkCache = artworkCache;
        _mediaPoolService = mediaPoolService;
        _logger = logger;

        // Navigation comes through ShowCollection (called directly by the host); this VM no longer
        // observes the collection-change broadcast.
        _messageBus.Subscribe<MediaEngineTrackPositionChangedEvent>(OnPositionChanged);

        // A pool change relocates the feed's files asynchronously (workflow engine); the pointer-flip node
        // publishes this once the feed points at its new pool. Re-resolve the pool name and end any in-flight
        // "Reassigning…" state. Also fires on download completion — a no-op re-resolve in that case.
        _messageBus.SubscribeAsync<PodcastLibraryUpdatedEvent>(_ => RefreshPoolAsync());

        ItemDoubleClickedCommand = ReactiveCommand.Create<int>(PlayAt);
        BackCommand = ReactiveCommand.Create(BackToSubscriptions);
    }

    public ObservableCollection<PodcastEpisodeViewModel> Episodes { get; } = [];

    public ICommand ItemDoubleClickedCommand { get; }

    public ICommand BackCommand { get; }

    public int SelectedEpisodeIndex
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = -1;

    public string FeedName
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string FeedAuthor
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string? ArtworkPath
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasArtwork));
        }
    }

    public bool HasArtwork => ArtworkPath is not null;

    // The media pool the feed's episodes download into, shown at the foot of the episode list. Empty when
    // the feed has no pool assigned or it has since been deleted, which hides the indicator.
    public string MediaPoolName
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(ShowPoolName));
        }
    } = string.Empty;

    // While a pool change submitted from this view is in flight (the relocation runs asynchronously on the
    // workflow engine), the foot shows a "Reassigning…" status instead of the pool name. Cleared when the
    // pointer-flip completes and PodcastLibraryUpdatedEvent reports the feed now sits in the target pool.
    public bool IsReassigning
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(ShowPoolName));
        }
    }

    public string ReassignStatus
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    // The pool name is shown only when we have one and aren't mid-reassignment (the spinner replaces it then).
    public bool ShowPoolName => MediaPoolName.Length > 0 && !IsReassigning;

    // Builds the per-feed view model that heads this episode list's artwork context menu. Supplied by the
    // owning grid VM so the menu's actions (change pool, locate, unsubscribe) reuse the grid's callbacks
    // instead of this VM duplicating them. Null until the grid wires it in.
    internal Func<PodcastFeed, PodcastFeedViewModel>? FeedViewModelFactory { get; set; }

    // The feed VM bound by the artwork overlay's PodcastContextMenuButton. Null until a feed is loaded.
    public PodcastFeedViewModel? CurrentFeedViewModel
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Navigation load: the host calls this directly when a podcast feed is opened. The episode load
    // is async (DB + listen state); it marshals its own UI writes, so a fire-and-forget launch here
    // is fine — the host has already switched to the Tracks view.
    public void ShowCollection(TrackCollection collection, TrackId? focusTrackId)
    {
        if (collection is PodcastFeed feed)
        {
            _ = LoadFeedAsync(feed);
        }
    }

    internal async Task LoadFeedAsync(PodcastFeed feedHeader)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IPodcastRepository>();

            var feed = await repository.GetFeedAsync(feedHeader.CollectionId);
            if (feed is null)
            {
                return;
            }

            // A property of the show, not of an episode, so it's settled once for the whole feed: if any
            // title leads with a number, this publisher numbers its titles and those numbers win over
            // <itunes:episode> for every row — including the unnumbered bonus items, which then read as
            // having no number rather than borrowing the tag's unrelated running count.
            var episodes = feed.OrderedTracks.OfType<PodcastEpisode>().ToList();
            var feedNumbersTitles = episodes.Exists(e => EpisodeTitleNumber.Parse(e.Name) is not null);

            var rows = new List<PodcastEpisodeViewModel>();
            foreach (var episode in episodes)
            {
                var listenState = await repository.GetListenStateAsync(episode.EpisodeGuid);
                rows.Add(BuildRow(episode, listenState, feedNumbersTitles));
            }

            var artworkPath = await _artworkCache.GetLocalPathAsync(feed.ImageUrl);
            var poolName = feed.DownloadPoolId is { } poolId
                ? _mediaPoolService.GetById(poolId)?.Name ?? string.Empty
                : string.Empty;

            await RunOnUi(() =>
            {
                _feed = feed;
                FeedName = feed.Name;
                FeedAuthor = feed.Artist;
                ArtworkPath = artworkPath;
                MediaPoolName = poolName;
                CurrentFeedViewModel = FeedViewModelFactory?.Invoke(feed);

                _episodesByTrackId.Clear();
                Episodes.Clear();
                foreach (var row in rows)
                {
                    Episodes.Add(row);
                    _episodesByTrackId[row.Episode.Id] = row;
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Podcast] Failed to load episodes");
        }
    }

    // Called by the grid VM when a pool change is submitted from this view's header menu, so the foot shows
    // progress while the (asynchronous) relocation runs. The target pool id lets RefreshPoolAsync tell this
    // relocation's completion apart from an unrelated library update (e.g. a download finishing mid-move).
    internal void BeginReassign(MediaPoolId targetPoolId, string targetPoolName)
    {
        OnUi(() =>
        {
            _reassignTargetPoolId = targetPoolId;
            ReassignStatus = $"Reassigning to {targetPoolName}…";
            IsReassigning = true;
        });
    }

    // Re-reads the feed after a library update and reflects it at the foot, ending the "Reassigning…" state
    // once the feed actually sits in the pool we were moving it to. A relocation re-points every episode's
    // LocalPath in the DB, so the loaded (still-open) feed keeps the old, now-missing paths in memory —
    // playback resolves against those and would fail until a restart. We re-point the in-memory episodes here
    // (in place, since the row view models share those instances) so the moved files play without a restart.
    private async Task RefreshPoolAsync()
    {
        var collectionId = _feed?.CollectionId;
        if (collectionId is null)
        {
            return;
        }

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IPodcastRepository>();
            var feed = await repository.GetFeedAsync(collectionId.Value);
            if (feed is null)
            {
                return;
            }

            var poolId = feed.DownloadPoolId;
            var poolName = poolId is { } id ? _mediaPoolService.GetById(id)?.Name ?? string.Empty : string.Empty;

            // Resolve each episode's fresh path and on-disk state off the UI thread (File.Exists touches disk).
            var paths = feed.Episodes.ToDictionary(
                e => e.Id,
                e => (Local: e.LocalPath, Downloaded: e.LocalPath is { Length: > 0 } p && File.Exists(p)));

            await RunOnUi(() =>
            {
                if (_feed is null)
                {
                    return;
                }

                _feed.DownloadPoolId = poolId;
                MediaPoolName = poolName;

                foreach (var (id, row) in _episodesByTrackId)
                {
                    if (paths.TryGetValue(id, out var refreshed))
                    {
                        row.Episode.LocalPath = refreshed.Local;
                        row.IsDownloaded = refreshed.Downloaded;
                    }
                }

                // Only end the spinner once the feed sits in the pool we were moving it to; a library update
                // from another cause (a download completing) leaves an in-flight move still running.
                if (IsReassigning && poolId == _reassignTargetPoolId)
                {
                    IsReassigning = false;
                    _reassignTargetPoolId = null;
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Podcast] Failed to refresh media pool");
        }
    }

    private void PlayAt(int index)
    {
        if (index < 0 || index >= Episodes.Count)
        {
            return;
        }

        Play(Episodes[index]);
    }

    private void BackToSubscriptions()
    {
        _messageBus.PublishLatest(new MediaBrowserViewChangedEvent(MediaBrowserViewType.MediaPanels));
    }

    private PodcastEpisodeViewModel BuildRow(PodcastEpisode episode, ListenState? listenState, bool feedNumbersTitles)
    {
        var row = new PodcastEpisodeViewModel(episode, TogglePlayed, DownloadAsync)
        {
            FeedNumbersTitles = feedNumbersTitles,
            Played = listenState?.Played ?? false,
            ResumeSeconds = listenState?.PositionSeconds ?? 0,
            IsDownloaded = episode.LocalPath is { Length: > 0 } path && File.Exists(path)
        };

        if (episode.Duration > TimeSpan.Zero && row.ResumeSeconds > 0)
        {
            row.Progress = Math.Clamp(row.ResumeSeconds / episode.Duration.TotalSeconds, 0, 1);
        }

        return row;
    }

    private void Play(PodcastEpisodeViewModel row)
    {
        if (_feed is null)
        {
            return;
        }

        if (row.ResumeSeconds > 0 && !row.Played)
        {
            _pendingResume = (row.Episode.Id, row.ResumeSeconds);
        }

        _messageBus.PublishTrackChange(_feed, row.Episode.Index);
    }

    private void TogglePlayed(PodcastEpisodeViewModel row)
    {
        row.Played = !row.Played;
        row.Progress = row.Played ? 1 : 0;
        EnqueueSave(new ListenState
        {
            EpisodeGuid = row.Episode.EpisodeGuid,
            Played = row.Played,
            PositionSeconds = row.Played ? row.Episode.Duration.TotalSeconds : 0,
            LastPlayedAt = DateTime.UtcNow
        });
    }

    private async Task DownloadAsync(PodcastEpisodeViewModel row)
    {
        if (!row.CanDownload)
        {
            return;
        }

        using var cts = new CancellationTokenSource();
        row.BeginDownload(cts);
        try
        {
            var progress = new Progress<double>(p => row.DownloadProgress = p);
            var path = await _downloadService.DownloadAsync(row.Episode, progress, cts.Token);
            row.IsDownloaded = path is not null;
            if (path is not null)
            {
                // Refresh the subscriptions grid so its "Locate in file system" action picks up
                // that this feed now has episodes on disk.
                _messageBus.Publish(new PodcastLibraryUpdatedEvent());
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            row.EndDownload();
        }
    }

    private void OnPositionChanged(MediaEngineTrackPositionChangedEvent e)
    {
        // Delivered off the UI thread on frequent position ticks. The rows it updates are bound, and
        // the lookup dictionary is (re)built on the dispatcher, so run the whole handler there.
        OnUi(() =>
        {
            if (!_episodesByTrackId.TryGetValue(e.TrackId, out var row))
            {
                return;
            }

            if (_pendingResume is { } resume && resume.Track == e.TrackId && e.Duration > TimeSpan.Zero)
            {
                _pendingResume = null;
                if (resume.Seconds < e.Duration.TotalSeconds * (PlayedThresholdPercent / 100.0))
                {
                    _audioPlayService.Position = (float)(resume.Seconds / e.Duration.TotalSeconds * 100.0);
                    return;
                }
            }

            row.Progress = Math.Clamp(e.Position / 100.0, 0, 1);

            if (e.Position >= PlayedThresholdPercent && !row.Played)
            {
                row.Played = true;
                EnqueueSave(new ListenState
                {
                    EpisodeGuid = row.Episode.EpisodeGuid,
                    Played = true,
                    PositionSeconds = e.Duration.TotalSeconds,
                    LastPlayedAt = DateTime.UtcNow
                });
                return;
            }

            if (ShouldSave(e.TrackId))
            {
                EnqueueSave(new ListenState
                {
                    EpisodeGuid = row.Episode.EpisodeGuid,
                    Played = row.Played,
                    PositionSeconds = e.Position / 100.0 * e.Duration.TotalSeconds,
                    LastPlayedAt = DateTime.UtcNow
                });
            }
        });
    }

    private bool ShouldSave(TrackId trackId)
    {
        var now = DateTime.UtcNow;
        if (_lastSaved.TryGetValue(trackId, out var last) && now - last < SaveInterval)
        {
            return false;
        }

        _lastSaved[trackId] = now;
        return true;
    }

    // Chains a save onto the serial tail so saves for this VM commit one-at-a-time in submission order,
    // preventing a stale position (whose scope opened first) from landing after — and clobbering — a newer
    // one. SaveListenStateAsync swallows its own faults, so the previous tail never faults the chain.
    private void EnqueueSave(ListenState state)
    {
        lock (_saveLock)
        {
            var previous = _saveTail;
            _saveTail = SaveAfterAsync(previous, state);
        }
    }

    private async Task SaveAfterAsync(Task previous, ListenState state)
    {
        await previous;
        await SaveListenStateAsync(state);
    }

    private async Task SaveListenStateAsync(ListenState state)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IPodcastRepository>();
            await repository.SaveListenStateAsync(state);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PodcastContext>>().SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Podcast] Failed to save listen state");
        }
    }
}