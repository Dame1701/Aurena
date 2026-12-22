// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Podcast.Plugin.Data.Models;

namespace Podcast.Plugin.Data.Repository;

// Write methods stage changes on the context but never call SaveChanges; the caller that owns the
// scope commits via IUnitOfWork<PodcastContext>.
internal sealed class PodcastRepository(PodcastContext context) : IPodcastRepository
{

    public async Task<IReadOnlyList<PodcastFeed>> GetSubscriptionsAsync(CancellationToken cancellationToken = default)
    {
        return await context.Feeds
            .AsNoTracking()
            .OrderBy(f => f.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<PodcastLibrarySearchResults> SearchLibraryAsync(
        string query, CancellationToken cancellationToken = default)
    {
        var term = query.Trim();
        if (term.Length == 0)
        {
            return new PodcastLibrarySearchResults([], []);
        }

        var pattern = $"%{term}%";

        var feedRows = await context.Feeds
            .AsNoTracking()
            .Where(f => EF.Functions.Like(f.Name, pattern) || EF.Functions.Like(f.Artist, pattern))
            .OrderBy(f => f.Name)
            .Select(f => new
            {
                f.CollectionId,
                f.Name,
                f.Artist
            })
            .ToListAsync(cancellationToken);

        var feeds = feedRows
            .Select(f => new PodcastFeedHit(f.CollectionId, f.Name, f.Artist))
            .ToList();

        // Only downloaded episodes (LocalPath set) are actually in the library; join each to its feed for
        // the show name + the collection id to open.
        var episodeRows = await (
                from e in context.Episodes.AsNoTracking()
                join f in context.Feeds.AsNoTracking() on e.FeedId equals f.CollectionId
                where e.LocalPath != null && e.LocalPath != "" && EF.Functions.Like(e.Name, pattern)
                orderby e.Name
                select new
                {
                    e.Id,
                    e.Name,
                    e.LocalPath,
                    FeedCollectionId = f.CollectionId,
                    FeedName = f.Name
                })
            .ToListAsync(cancellationToken);

        var episodes = episodeRows
            .Select(e => new PodcastEpisodeHit(
                e.Id, e.Name, FormatOf(e.LocalPath!), e.FeedCollectionId, e.FeedName))
            .ToList();

        return new PodcastLibrarySearchResults(feeds, episodes);
    }

    public async Task<PodcastFeed?> GetFeedAsync(Guid collectionId, CancellationToken cancellationToken = default)
    {
        return await context.Feeds
            .AsNoTracking()
            .Include(f => f.Episodes)
            .FirstOrDefaultAsync(f => f.CollectionId == collectionId, cancellationToken);
    }

    public async Task<bool> IsSubscribedAsync(string feedUrl, CancellationToken cancellationToken = default)
    {
        return await context.Feeds.AnyAsync(f => f.FeedUrl == feedUrl, cancellationToken);
    }

    public Task<PodcastFeed> SubscribeAsync(PodcastFeed feed, CancellationToken cancellationToken = default)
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

        context.Feeds.Add(feed);
        return Task.FromResult(feed);
    }

    public async Task UnsubscribeAsync(Guid collectionId, CancellationToken cancellationToken = default)
    {
        var feed = await context.Feeds
            .Include(f => f.Episodes)
            .FirstOrDefaultAsync(f => f.CollectionId == collectionId, cancellationToken);
        if (feed is null)
        {
            return;
        }

        var episodeGuids = feed.Episodes.Select(e => e.EpisodeGuid).ToList();
        if (episodeGuids.Count > 0)
        {
            var listenStates = await context.ListenStates
                .Where(s => episodeGuids.Contains(s.EpisodeGuid))
                .ToListAsync(cancellationToken);
            context.ListenStates.RemoveRange(listenStates);
        }

        context.Feeds.Remove(feed);
    }

    public async Task<MediaPoolId?> GetFeedPoolAsync(Guid collectionId, CancellationToken cancellationToken = default)
    {
        return await context.Feeds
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
        var feed = await context.Feeds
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
    }

    public async Task<IReadOnlyList<PodcastEpisode>> SyncEpisodesAsync(
        Guid collectionId, PodcastFeed freshFeed, CancellationToken cancellationToken = default)
    {
        var feed = await context.Feeds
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
                current.EpisodeNumber = fresh.EpisodeNumber;
                current.SeasonNumber = fresh.SeasonNumber;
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

        return added;
    }

    public async Task SetEpisodeLocalPathAsync(
        TrackId episodeId, string localPath, CancellationToken cancellationToken = default)
    {
        var episode = await context.Episodes.FirstOrDefaultAsync(e => e.Id == episodeId, cancellationToken);
        if (episode is null)
        {
            return;
        }

        episode.LocalPath = localPath;
    }

    public async Task<ListenState?> GetListenStateAsync(string episodeGuid,
        CancellationToken cancellationToken = default)
    {
        return await context.ListenStates
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.EpisodeGuid == episodeGuid, cancellationToken);
    }

    public async Task SaveListenStateAsync(ListenState state, CancellationToken cancellationToken = default)
    {
        var existing = await context.ListenStates
            .FirstOrDefaultAsync(s => s.EpisodeGuid == state.EpisodeGuid, cancellationToken);

        if (existing is null)
        {
            context.ListenStates.Add(state);
        }
        else
        {
            existing.PositionSeconds = state.PositionSeconds;
            existing.Played = state.Played;
            existing.LastPlayedAt = state.LastPlayedAt;
        }
    }

    // A downloaded episode's badge: its file extension upper-cased (e.g. "MP3", "M4A"); empty when none.
    private static string FormatOf(string localPath)
        => Path.GetExtension(localPath).TrimStart('.').ToUpperInvariant();
}