// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Extensions;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Icons;
using Aurena.UI.TrackList;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;

namespace RetroFormats.Plugin.Library;

// "Open source" for a retro subsong seen away from its collection — in a playlist, the play queue, or search
// results. Opens the owning retro collection focused on the subsong, so the user lands on the exact row.
// Contributed and discovered: only offered for retro-source tracks not already shown in their own collection
// (CanExecute), so a subsong's home view never lists a redundant "open the collection you're already in".
internal sealed class OpenTrackSourceAction(
    IServiceScopeFactory scopeFactory,
    RetroCollectionLoader loader,
    IMemoryMessageBus messageBus,
    ILogger<OpenTrackSourceAction> logger) : ITrackContextAction
{
    public string Label => "Open source";

    // The retro machine glyph — "Open source" opens the owning collection, so it reads as the collection's entry.
    public IconDescriptor? IconKind => PackIconPhosphorIconsKind.Cpu;

    // Navigation, below the playback gestures but above tools and the reveal utility.
    public int Order => 30;

    public bool CanExecute(TrackActionContext context)
        => context.Track.SourceId == RetroTrack.Source && context.Collection is not RetroTrackCollection;

    public void Execute(TrackActionContext context)
    {
        // Fire-and-forget: the row menu invokes Execute synchronously, but resolving the subsong's collection
        // (DB) and hydrating it are async. Failures are logged, never surfaced — an unresolvable source is a no-op.
        _ = OpenAsync(context.Track.Id);
    }

    private async Task OpenAsync(TrackId trackId)
    {
        try
        {
            RetroCollectionId? collectionId;
            using (var scope = scopeFactory.CreateScope())
            {
                var repository = scope.ServiceProvider.GetRequiredService<RetroRepository>();
                collectionId = (await repository.FindTrackByIdAsync(trackId))?.CollectionId;
            }

            // Hydrate then publish, exactly as global search's track hits do — the host re-resolves the
            // native collection by id and opens the detail view focused on the subsong.
            if (collectionId is { } id && await loader.LoadAsync(id) is { } collection)
            {
                messageBus.PublishOpenCollection(collection, trackId);
            }
        }
        catch (Exception ex)
        {
            logger.LogUiOperationFailed("open track source", ex);
        }
    }
}