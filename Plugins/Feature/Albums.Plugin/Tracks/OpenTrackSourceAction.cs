// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;
using Albums.Plugin.Data.Repository;
using Aurena.Core.Extensions;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Icons;
using Aurena.UI.TrackList;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Albums.Plugin.Tracks;

// "Open source" for an album track seen away from its album — in a playlist, the play queue, or search
// results. Opens the owning album focused on the track, so the user lands on the exact row. Contributed and
// discovered: only offered for album-source tracks not already shown in their own album (CanExecute), so a
// track's home album view never lists a redundant "open the album you're already in".
internal sealed class OpenTrackSourceAction(
    IServiceScopeFactory scopeFactory,
    AlbumTrackStore trackStore,
    IMemoryMessageBus messageBus,
    ILogger<OpenTrackSourceAction> logger) : ITrackContextAction
{
    public string Label => "Open source";

    // The album glyph — "Open source" opens the owning album, so it reads as the album's own entry.
    public IconDescriptor? IconKind => PackIconPhosphorIconsKind.VinylRecord;

    // Navigation, below the playback gestures but above tools and the reveal utility.
    public int Order => 30;

    public bool CanExecute(TrackActionContext context)
        => context.Track.SourceId == AlbumFacetMapper.Source && context.Collection is not Album;

    public void Execute(TrackActionContext context)
    {
        // Fire-and-forget: the row menu invokes Execute synchronously, but resolving the album (DB) and
        // hydrating it are async. Failures are logged, never surfaced — an unresolvable source is a no-op.
        _ = OpenAsync(context.Track.Id);
    }

    private async Task OpenAsync(TrackId trackId)
    {
        try
        {
            AlbumId albumId;
            using (var scope = scopeFactory.CreateScope())
            {
                var repository = scope.ServiceProvider.GetRequiredService<IAlbumReader>();
                var tracks = await repository.GetTracksByIdsAsync([trackId]);
                if (tracks.FirstOrDefault() is not { } track)
                {
                    return;
                }

                albumId = track.AlbumId;
            }

            // Hydrate then publish, exactly as global search's track hits do — the host re-resolves the
            // native album by id and opens the detail view focused on the track.
            if (await trackStore.GetHydratedItemAsync((Guid)albumId) is { } album)
            {
                messageBus.PublishOpenCollection(album, trackId);
            }
        }
        catch (Exception ex)
        {
            logger.LogUiOperationFailed("open track source", ex);
        }
    }
}