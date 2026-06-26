// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Scan;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Library;

// Shared on-demand open path: hydrates a collection's tracks and wraps it in a playable
// RetroTrackCollection. Used by both the grid (tile click) and search results (result click), so the
// hydrate-and-build logic lives once.
internal sealed class RetroCollectionLoader(
    IMediaPoolService mediaPoolService,
    RetroScanService scanService,
    IAudioPlayService audioPlayService,
    RetroFormatsSettings settings)
{
    public async Task<RetroTrackCollection?> LoadAsync(RetroCollectionId id)
    {
        var pools = (await mediaPoolService.GetAllAsync()).ToDictionary(p => p.Id);
        var collection = await scanService.LoadCollectionWithTracksAsync(
            id, pools, settings.MinSubsongDurationSeconds, PlayingTrackIdIn(id));
        if (collection is null)
        {
            return null;
        }

        return new RetroTrackCollection
        {
            CollectionId = (Guid)collection.Id,
            Name = RetroCollectionNaming.DisplayName(collection.CustomName, collection.Name),
            OrderedTracks = collection.Tracks.Cast<ITrack>().ToList(),
            SourceCollection = collection
        };
    }

    // The currently-playing subsong's id when (and only when) the collection being loaded is the one
    // playing — so the duration filter exempts it. Null for any other collection, which filters normally.
    private TrackId? PlayingTrackIdIn(RetroCollectionId id)
        => audioPlayService.PlayingTrackCollection is { } playing && playing.CollectionId == (Guid)id
            ? audioPlayService.GetTrackFromIndex(audioPlayService.PlayingTrackIndex)?.Id
            : null;
}