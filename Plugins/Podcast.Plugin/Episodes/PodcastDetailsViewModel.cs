// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Windows.Input;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.UI;
using Aurena.UI.Threading;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Podcast.Plugin.Artwork;
using Podcast.Plugin.Data.Repository;
using Podcast.Plugin.Download;
using Podcast.Plugin.Events;
using Podcast.Plugin.Data.Models;
using ReactiveUI;

namespace Podcast.Plugin.Episodes;

internal sealed class PodcastDetailsViewModel : ReactiveObject, IPluginDetailsViewModel
{
    private const double PlayedThresholdPercent = 98.0;
    private static readonly TimeSpan SaveInterval = TimeSpan.FromSeconds(10);
    private readonly IPodcastArtworkCache _artworkCache;
    private readonly IAudioPlayService _audioPlayService;
    private readonly IDispatcher _dispatcher;
    private readonly IEpisodeDownloadService _downloadService;

    private readonly Dictionary<TrackId, PodcastEpisodeViewModel> _episodesByTrackId = new();
    private readonly Dictionary<TrackId, DateTime> _lastSaved = new();
    private readonly ILogger<PodcastDetailsViewModel> _logger;
    private readonly IMemoryMessageBus _messageBus;

    private readonly IServiceScopeFactory _scopeFactory;

    private PodcastFeed? _feed;
    private (TrackId Track, double Seconds)? _pendingResume;

    public PodcastDetailsViewModel(
        IServiceScopeFactory scopeFactory,
        IMemoryMessageBus messageBus,
        IAudioPlayService audioPlayService,
        IEpisodeDownloadService downloadService,
        IPodcastArtworkCache artworkCache,
        IDispatcher dispatcher,
        ILogger<PodcastDetailsViewModel> logger)
    {
        _scopeFactory = scopeFactory;
        _messageBus = messageBus;
        _audioPlayService = audioPlayService;
        _downloadService = downloadService;
        _artworkCache = artworkCache;
        _dispatcher = dispatcher;
        _logger = logger;

        // Navigation comes through ShowCollection (called directly by the host); this VM no longer
        // observes the collection-change broadcast.
        _messageBus.Subscribe<MediaEngineTrackPositionChangedEvent>(OnPositionChanged);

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

            var rows = new List<PodcastEpisodeViewModel>();
            foreach (var episode in feed.OrderedTracks.OfType<PodcastEpisode>())
            {
                var listenState = await repository.GetListenStateAsync(episode.EpisodeGuid);
                rows.Add(BuildRow(episode, listenState));
            }

            var artworkPath = await _artworkCache.GetLocalPathAsync(feed.ImageUrl);

            await _dispatcher.InvokeAsync(() =>
            {
                _feed = feed;
                FeedName = feed.Name;
                FeedAuthor = feed.Artist;
                ArtworkPath = artworkPath;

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
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.MediaPanels));
    }

    private PodcastEpisodeViewModel BuildRow(PodcastEpisode episode, ListenState? listenState)
    {
        var row = new PodcastEpisodeViewModel(episode, TogglePlayed, DownloadAsync)
        {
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

        _messageBus.Publish(new MediaEngineTrackChangedEvent(_feed, row.Episode.Index));
    }

    private void TogglePlayed(PodcastEpisodeViewModel row)
    {
        row.Played = !row.Played;
        row.Progress = row.Played ? 1 : 0;
        _ = SaveListenStateAsync(new ListenState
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
        _dispatcher.Post(() =>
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
                _ = SaveListenStateAsync(new ListenState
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
                _ = SaveListenStateAsync(new ListenState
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