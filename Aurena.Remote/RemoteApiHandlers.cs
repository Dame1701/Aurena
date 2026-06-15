// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Remote;
using Aurena.Core.Services;
using Aurena.Core.TypedIds;
using Aurena.Remote.Dtos;
using Microsoft.AspNetCore.Http;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;

namespace Aurena.Remote;

// The pure request-handling logic for the Remote API, lifted out of the inline minimal-API lambdas in
// RemoteApiService so each endpoint is unit-testable without Kestrel. Each method takes its
// dependencies + parsed inputs and returns an IResult (via TypedResults, which exposes status/value
// for assertions). RemoteApiService.Map*Endpoints simply registers routes that delegate here.
internal static class RemoteApiHandlers
{
    // ── Playback ─────────────────────────────────────────────────────────────────

    public static IResult GetPlaybackState(IAudioPlayService audioService)
    {
        var track = audioService.GetTrackFromIndex(audioService.PlayingTrackIndex);
        return TypedResults.Ok(new PlaybackStateDto(
            audioService.State.ToString(),
            audioService.PlayingTrackIndex,
            track?.Name,
            audioService.PlayingTrackCollection?.Name,
            (audioService.PlayingTrackCollection as IAttributedCollection)?.Artist,
            audioService.Position,
            track?.Duration.TotalSeconds));
    }

    public static IResult GetPlaybackCollection(IAudioPlayService audioService)
    {
        var collection = audioService.PlayingTrackCollection;
        if (collection is null)
        {
            return TypedResults.NoContent();
        }

        return TypedResults.Ok(TrackCollectionMapper.ToDto(collection));
    }

    public static IResult Play(IAudioPlayService audioService)
    {
        audioService.Play();
        return TypedResults.Ok();
    }

    public static IResult Pause(IAudioPlayService audioService)
    {
        audioService.Pause();
        return TypedResults.Ok();
    }

    public static IResult Next(IAudioPlayService audioService)
    {
        audioService.SkipNextTrack();
        return TypedResults.Ok();
    }

    public static IResult Previous(IAudioPlayService audioService)
    {
        audioService.SkipPreviousTrack();
        return TypedResults.Ok();
    }

    public static IResult Seek(IAudioPlayService audioService, float position)
    {
        audioService.Position = Math.Clamp(position, 0f, 100f);
        return TypedResults.Ok();
    }

    public static async Task<IResult> PlayCollection(
        string id, IAudioPlayService audioService, IMemoryMessageBus messageBus, List<ITrackStore> trackStores)
    {
        if (!Guid.TryParse(id, out var guid))
        {
            return TypedResults.BadRequest("Invalid id format");
        }

        var collection = await ResolveCollectionAsync(guid, trackStores);
        if (collection is null)
        {
            return TypedResults.NotFound();
        }

        PublishBrowse(messageBus, collection);
        messageBus.Publish(new MediaEngineTrackChangedEvent(collection, 0));
        return TypedResults.Ok();
    }

    public static async Task<IResult> PlayCollectionTrack(
        string id, string trackId, IMemoryMessageBus messageBus, List<ITrackStore> trackStores)
    {
        if (!Guid.TryParse(id, out var collectionGuid))
        {
            return TypedResults.BadRequest("Invalid collection id format");
        }

        var collection = await ResolveCollectionAsync(collectionGuid, trackStores);
        if (collection is null)
        {
            return TypedResults.NotFound();
        }

        TrackId parsedTrackId;
        try
        {
            parsedTrackId = TrackId.Parse(trackId);
        }
        catch
        {
            return TypedResults.BadRequest("Invalid track id format");
        }

        var trackIndex = collection.OrderedTracks.FindIndex(t => t.Id == parsedTrackId);
        if (trackIndex < 0)
        {
            return TypedResults.NotFound();
        }

        PublishBrowse(messageBus, collection);
        messageBus.Publish(new MediaEngineTrackChangedEvent(collection, trackIndex));
        return TypedResults.Ok();
    }

    public static async Task<IResult> BrowseCollection(
        string id, IMemoryMessageBus messageBus, List<ITrackStore> trackStores)
    {
        if (!Guid.TryParse(id, out var guid))
        {
            return TypedResults.BadRequest("Invalid id format");
        }

        var collection = await ResolveCollectionAsync(guid, trackStores);
        if (collection is null)
        {
            return TypedResults.NotFound();
        }

        PublishBrowse(messageBus, collection);
        return TypedResults.Ok();
    }

    // ── Volume ───────────────────────────────────────────────────────────────────

    public static IResult GetVolume(IAudioPlayService audioService)
    {
        return TypedResults.Ok(new VolumeStateDto((int)Math.Round(audioService.Volume * 100), audioService.IsMuted));
    }

    public static IResult SetVolume(IAudioPlayService audioService, IMemoryMessageBus messageBus, float volume)
    {
        audioService.Volume = Math.Clamp(volume, 0f, 100f) / 100f;
        messageBus.Publish(new VolumeChangedEvent(audioService.Volume, audioService.IsMuted));
        return TypedResults.Ok();
    }

    public static IResult SetMute(IAudioPlayService audioService, IMemoryMessageBus messageBus, bool muted)
    {
        audioService.IsMuted = muted;
        messageBus.Publish(new VolumeChangedEvent(audioService.Volume, audioService.IsMuted));
        return TypedResults.Ok();
    }

    // ── Search ───────────────────────────────────────────────────────────────────

    public static async Task<IResult> Search(
        string? q, string? types, List<IRemoteSearchProvider> searchProviders, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(q))
        {
            return TypedResults.BadRequest("q parameter is required");
        }

        var requestedTypes = types?
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => t.ToLowerInvariant())
            .ToHashSet();

        var tasks = searchProviders.Select(p => p.SearchAsync(q, ct));
        var results = await Task.WhenAll(tasks);

        var flat = results.SelectMany(r => r);
        if (requestedTypes is not null)
        {
            flat = flat.Where(r => requestedTypes.Contains(r.Type.ToLowerInvariant()));
        }

        return TypedResults.Ok(flat);
    }

    // ── Theme ────────────────────────────────────────────────────────────────────

    public static IResult GetTheme(IAccentColorResolver accentResolver)
    {
        return TypedResults.Ok(new ThemeStateDto(accentResolver.GetAccentHex()));
    }

    // ── Artwork ──────────────────────────────────────────────────────────────────

    public static async Task<IResult> GetArtwork(string collectionId, List<ITrackStore> trackStores)
    {
        if (!Guid.TryParse(collectionId, out var guid))
        {
            return TypedResults.BadRequest("Invalid id format");
        }

        TrackCollection? collection = null;
        foreach (var store in trackStores)
        {
            collection = store.GetItem(guid);
            if (collection is not null)
            {
                break;
            }
        }

        var artworkPath = (collection as IArtworkCollection)?.ArtworkPath;
        if (artworkPath is null || !File.Exists(artworkPath))
        {
            return TypedResults.NotFound();
        }

        var ms = new MemoryStream();
        using (var image = await Image.LoadAsync(artworkPath))
        {
            image.Mutate(x => x.Resize(new ResizeOptions
            {
                Size = new Size(200, 200),
                Mode = ResizeMode.Crop,
                Position = AnchorPositionMode.Center
            }));
            await image.SaveAsPngAsync(ms);
        }

        ms.Position = 0;
        return TypedResults.File(ms, "image/png");
    }

    // ── Shared ───────────────────────────────────────────────────────────────────

    // Hydrates the collection (with its tracks) on demand — the resident store holds track-less
    // summaries, so browse/play need the shared hydration seam to get a track-bearing collection.
    internal static async Task<TrackCollection?> ResolveCollectionAsync(Guid id, List<ITrackStore> trackStores)
    {
        foreach (var store in trackStores)
        {
            var collection = await store.GetHydratedItemAsync(id);
            if (collection is not null)
            {
                return collection;
            }
        }

        return null;
    }

    // The view-change carries the collection so the host only navigates into the Tracks view
    // when the selected plugin owns it (i.e. the user is on the matching tab — e.g. Albums).
    // On any other tab the host ignores the navigation and just updates the collection under
    // the covers, so a remote action never replaces a foreign tab with an empty details panel.
    internal static void PublishBrowse(IMemoryMessageBus messageBus, TrackCollection collection)
    {
        messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(collection));
        messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks, collection));
    }
}
