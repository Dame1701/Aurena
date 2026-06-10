// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Podcast.Plugin.Models;

namespace Podcast.Plugin.Data.Repository;

internal sealed class PodcastRepository : IPodcastRepository
{
    private readonly PodcastContext _context;

    public PodcastRepository(PodcastContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<PodcastFeed>> GetSubscriptionsAsync(CancellationToken cancellationToken = default)
    {
        return await _context.Feeds
            .AsNoTracking()
            .OrderBy(f => f.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<PodcastFeed?> GetFeedAsync(Guid collectionId, CancellationToken cancellationToken = default)
    {
        return await _context.Feeds
            .AsNoTracking()
            .Include(f => f.Episodes)
            .FirstOrDefaultAsync(f => f.CollectionId == collectionId, cancellationToken);
    }

    public async Task<bool> IsSubscribedAsync(string feedUrl, CancellationToken cancellationToken = default)
    {
        return await _context.Feeds.AnyAsync(f => f.FeedUrl == feedUrl, cancellationToken);
    }

    public async Task<PodcastFeed> SubscribeAsync(PodcastFeed feed, CancellationToken cancellationToken = default)
    {
        if (feed.CollectionId == Guid.Empty)
        {
            feed.CollectionId = Guid.NewGuid();
        }

        feed.LastChecked = DateTime.UtcNow;

        foreach (var episode in feed.Episodes)
        {
            episode.FeedId = feed.CollectionId;
        }

        _context.Feeds.Add(feed);
        await _context.SaveChangesAsync(cancellationToken);
        return feed;
    }

    public async Task UnsubscribeAsync(Guid collectionId, CancellationToken cancellationToken = default)
    {
        var feed = await _context.Feeds
            .Include(f => f.Episodes)
            .FirstOrDefaultAsync(f => f.CollectionId == collectionId, cancellationToken);
        if (feed is null)
        {
            return;
        }

        var episodeGuids = feed.Episodes.Select(e => e.EpisodeGuid).ToList();
        if (episodeGuids.Count > 0)
        {
            var listenStates = await _context.ListenStates
                .Where(s => episodeGuids.Contains(s.EpisodeGuid))
                .ToListAsync(cancellationToken);
            _context.ListenStates.RemoveRange(listenStates);
        }

        _context.Feeds.Remove(feed);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<MediaPoolId?> GetFeedPoolAsync(Guid collectionId, CancellationToken cancellationToken = default)
    {
        return await _context.Feeds
            .AsNoTracking()
            .Where(f => f.CollectionId == collectionId)
            .Select(f => f.DownloadPoolId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task RelocateFeedAsync(
        Guid collectionId,
        MediaPoolId newPoolId,
        IReadOnlyDictionary<TrackId, string> newLocalPaths,
        CancellationToken cancellationToken = default)
    {
        var feed = await _context.Feeds
            .Include(f => f.Episodes)
            .FirstOrDefaultAsync(f => f.CollectionId == collectionId, cancellationToken);
        if (feed is null)
        {
            return;
        }

        feed.DownloadPoolId = newPoolId;

        foreach (var episode in feed.Episodes)
        {
            if (newLocalPaths.TryGetValue(episode.Id, out var newPath))
            {
                episode.LocalPath = newPath;
            }
        }

        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PodcastEpisode>> SyncEpisodesAsync(
        Guid collectionId, PodcastFeed freshFeed, CancellationToken cancellationToken = default)
    {
        var feed = await _context.Feeds
            .Include(f => f.Episodes)
            .FirstOrDefaultAsync(f => f.CollectionId == collectionId, cancellationToken);

        if (feed is null)
        {
            return [];
        }

        feed.LastChecked = DateTime.UtcNow;
        feed.LastBuildDate = freshFeed.LastBuildDate;

        var existing = feed.Episodes.ToDictionary(e => e.EpisodeGuid);
        var added = new List<PodcastEpisode>();

        foreach (var fresh in freshFeed.Episodes)
        {
            if (existing.TryGetValue(fresh.EpisodeGuid, out var current))
            {
                current.Name = fresh.Name;
                current.Index = fresh.Index;
                current.Duration = fresh.Duration;
                current.EnclosureUrl = fresh.EnclosureUrl;
                current.PublishedAt = fresh.PublishedAt;
                current.Description = fresh.Description;
            }
            else
            {
                fresh.FeedId = feed.CollectionId;
                feed.Episodes.Add(fresh);
                added.Add(fresh);
            }
        }

        await _context.SaveChangesAsync(cancellationToken);
        return added;
    }

    public async Task SetEpisodeLocalPathAsync(
        TrackId episodeId, string localPath, CancellationToken cancellationToken = default)
    {
        var episode = await _context.Episodes.FirstOrDefaultAsync(e => e.Id == episodeId, cancellationToken);
        if (episode is null)
        {
            return;
        }

        episode.LocalPath = localPath;
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<ListenState?> GetListenStateAsync(string episodeGuid,
        CancellationToken cancellationToken = default)
    {
        return await _context.ListenStates
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.EpisodeGuid == episodeGuid, cancellationToken);
    }

    public async Task SaveListenStateAsync(ListenState state, CancellationToken cancellationToken = default)
    {
        var existing = await _context.ListenStates
            .FirstOrDefaultAsync(s => s.EpisodeGuid == state.EpisodeGuid, cancellationToken);

        if (existing is null)
        {
            _context.ListenStates.Add(state);
        }
        else
        {
            existing.PositionSeconds = state.PositionSeconds;
            existing.Played = state.Played;
            existing.LastPlayedAt = state.LastPlayedAt;
        }

        await _context.SaveChangesAsync(cancellationToken);
    }
}