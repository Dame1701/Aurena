// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Albums.Plugin.Albums;
using Albums.Plugin.Data.Models;
using Albums.Plugin.Events;
using Albums.Plugin.Tracks;
using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace Albums.Plugin.Tests;

// A finished per-album loudness analysis flashes the album's artwork — the same acknowledgement a completed
// rescan gives, because the action's only other visible result is a badge the user may not be watching. Both
// surfaces flash independently: the grid tile from the tab's subscription, the open detail header from the
// track list's. The engine's completion event is generic, so each handler must recognise the album source and
// read the album id back out of the opaque scope key.
public sealed class AlbumLoudnessFlashTests
{
    private static readonly SourceId OtherSource = (SourceId)new Guid("f347d0d8-7034-46fd-ac2d-4ffb6018df56");

    [Fact]
    public void CompletedAnalysis_FlashesTheGridTile()
    {
        using var harness = new AlbumsPluginViewModelHarness();
        var album = SeedGridAlbum(harness);
        var tile = MaterialiseTile(harness);

        harness.Bus.PublishSync(new ScopedLoudnessAnalysisCompletedEvent(
            AlbumFacetMapper.Source, album.Id.ToString()));

        Assert.Equal(1, tile.FlashToken);
    }

    [Fact]
    public void CompletedAnalysisOfAnotherAlbum_LeavesThisTileAlone()
    {
        using var harness = new AlbumsPluginViewModelHarness();
        SeedGridAlbum(harness);
        var tile = MaterialiseTile(harness);

        harness.Bus.PublishSync(new ScopedLoudnessAnalysisCompletedEvent(
            AlbumFacetMapper.Source, AlbumId.Generate().ToString()));

        Assert.Equal(0, tile.FlashToken);
    }

    [Fact]
    public void CompletedAnalysisOfAnotherPluginsCollection_IsIgnored()
    {
        // A retro collection finishing must not flash an album, even in the freak case its id parses — the
        // source is what says whose collection it is.
        using var harness = new AlbumsPluginViewModelHarness();
        var album = SeedGridAlbum(harness);
        var tile = MaterialiseTile(harness);

        harness.Bus.PublishSync(new ScopedLoudnessAnalysisCompletedEvent(OtherSource, album.Id.ToString()));

        Assert.Equal(0, tile.FlashToken);
    }

    [Fact]
    public async Task CompletedAnalysis_FlashesTheOpenDetailHeader()
    {
        using var harness = new TrackListViewModelHarness();
        var album = await harness.SeedAndOpenAlbumAsync();

        harness.Bus.PublishSync(new ScopedLoudnessAnalysisCompletedEvent(
            AlbumFacetMapper.Source, album.Id.ToString()));

        Assert.Equal(1, harness.Vm.CurrentAlbumViewModel!.FlashToken);
    }

    [Fact]
    public async Task CompletedAnalysisOfADifferentAlbum_LeavesTheOpenHeaderAlone()
    {
        using var harness = new TrackListViewModelHarness();
        await harness.SeedAndOpenAlbumAsync();

        harness.Bus.PublishSync(new ScopedLoudnessAnalysisCompletedEvent(
            AlbumFacetMapper.Source, AlbumId.Generate().ToString()));

        Assert.Equal(0, harness.Vm.CurrentAlbumViewModel!.FlashToken);
    }

    private static AlbumSnapshot SeedGridAlbum(AlbumsPluginViewModelHarness harness)
    {
        var snapshot = AlbumSnapshot.From(new Album("Rumours", "Fleetwood Mac", 1977)
        {
            DirectoryPath = "Fleetwood Mac/Rumours"
        });
        harness.Bus.PublishSync(new AlbumGridBatchLoadedEvent(ImmutableArray.Create(snapshot), true, true));
        return snapshot;
    }

    // Only a materialized tile can flash, and the grid creates view models lazily as tiles are realized —
    // touching the item is what a realized tile does.
    private static AlbumGridItemViewModel MaterialiseTile(AlbumsPluginViewModelHarness harness)
        => (AlbumGridItemViewModel)harness.Vm.Albums[0]!;
}