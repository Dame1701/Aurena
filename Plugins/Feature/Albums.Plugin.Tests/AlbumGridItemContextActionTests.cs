// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using System.Reactive.Linq;
using Albums.Plugin.Albums;
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Albums;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Icons;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using ReactiveUI;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tests;

// A contributed collection-level action (Export… is the one that ships) acting on an album from the grid.
// The grid deliberately holds TRACK-LESS summaries — its query includes only ArtistRef, and AlbumSelected
// publishes "the (track-less) summary" for the detail view to hydrate on demand. So the menu has to hydrate
// the album before handing it over; passing the grid's snapshot straight through gives the contributor an
// album with no tracks, which for export means silently offering an export of nothing.
public sealed class AlbumGridItemContextActionTests
{
    private readonly IAlbumStoreDouble _repository = Substitute.For<IAlbumStoreDouble>();

    [Fact]
    public async Task ContextAction_ReceivesTheHydratedAlbum_RatherThanTheTracklessGridSummary()
    {
        var (summary, hydrated) = AlbumWithAndWithoutTracks("Dreams", "The Chain");
        _repository.GetAlbumByIdReadOnlyAsync(hydrated.Id).Returns(hydrated);

        var action = new RecordingCollectionAction();
        var vm = CreateViewModel(summary, action);

        await InvokeAsync(vm.ContextActions.Single());

        Assert.NotNull(action.Received);
        Assert.Equal(2, action.Received.Collection.OrderedTracks.Count);
    }

    // The artist rides along because a TrackCollection cannot say who it belongs to, and the export dialog
    // names it in the window title.
    [Fact]
    public async Task ContextAction_ReceivesTheAlbumsArtistAsAttribution()
    {
        var (summary, hydrated) = AlbumWithAndWithoutTracks("Dreams");
        _repository.GetAlbumByIdReadOnlyAsync(hydrated.Id).Returns(hydrated);

        var action = new RecordingCollectionAction();
        var vm = CreateViewModel(summary, action);

        await InvokeAsync(vm.ContextActions.Single());

        Assert.Equal("Fleetwood Mac", action.Received?.Attribution);
    }

    // Nothing contributed means no entry — the mechanism, not each collection plugin, is what makes a missing
    // DLL remove its menu item (§17.6).
    [Fact]
    public void NoContributor_MeansNoContextMenuEntry()
    {
        var (summary, _) = AlbumWithAndWithoutTracks("Dreams");

        Assert.Empty(CreateViewModel(summary).ContextActions);
    }

    // The menu is built as one Order-sorted list, so each entry must carry the right Order: an album action
    // declares its own; an app-wide collection action (Export…) has none, so the album gives it the leading
    // slot (10, above the album's own items). The actual sort/separators live in the code-behind (needs a UI),
    // so this pins the sort input.
    [Fact]
    public void ContextActions_CarryOrder_CollectionActionsLeadAboveTheAlbumsOwn()
    {
        var (summary, _) = AlbumWithAndWithoutTracks("Dreams");
        var albumAction = new RecordingAlbumAction("Merge album…", 40);
        var collectionAction = new RecordingCollectionAction();

        var vm = new AlbumGridItemViewModel(
            Substitute.For<IAlbumArtworkCacheService>(),
            Substitute.For<IMediaPoolService>(),
            Substitute.For<IMemoryMessageBus>(),
            [albumAction],
            [collectionAction],
            ScopeFactoryReturning(_repository),
            Substitute.For<IWorkflowEngine>(),
            Substitute.For<IFolderContentRemover>(),
            summary);

        var byLabel = vm.ContextActions.ToDictionary(a => a.Label, a => a.Order);
        Assert.Equal(40, byLabel["Merge album…"]);
        Assert.Equal(10, byLabel["Do the thing…"]); // collection-wide action leads the album menu
    }

    // Executing through the ReactiveCommand and awaiting it: ICommand.Execute returns void, so firing it that
    // way would let the assertions run before the action had done anything.
    private static async Task InvokeAsync(AlbumContextActionViewModel action) =>
        await ((ReactiveCommand<Unit, Unit>)action.Command).Execute().FirstAsync();

    private AlbumGridItemViewModel CreateViewModel(
        Models.AlbumSnapshot summary, params ICollectionContextAction[] collectionActions) =>
        new(
            Substitute.For<IAlbumArtworkCacheService>(),
            Substitute.For<IMediaPoolService>(),
            Substitute.For<IMemoryMessageBus>(),
            [],
            collectionActions,
            ScopeFactoryReturning(_repository),
            Substitute.For<IWorkflowEngine>(),
            Substitute.For<IFolderContentRemover>(),
            summary);

    // The same album twice, sharing an id: the track-less summary the grid holds, and the hydrated row the
    // repository returns. Sharing the id is the point — the menu looks the album up by it.
    private static (Models.AlbumSnapshot Summary, Models.Album Hydrated) AlbumWithAndWithoutTracks(
        params string[] trackNames)
    {
        var id = AlbumId.Generate();
        var poolId = MediaPoolId.Generate();

        var hydrated = new Models.Album(id, "Rumours")
        {
            Artist = "Fleetwood Mac",
            MediaPoolId = poolId,
            DirectoryPath = "Fleetwood Mac/Rumours"
        };

        for (var i = 0; i < trackNames.Length; i++)
        {
            hydrated.Tracks.Add(new Models.AlbumTrack($"{i + 1:D2}.mp3")
            {
                Name = trackNames[i],
                Index = i + 1,
                DiscNumber = 1,
                MediaPoolId = poolId
            });
        }

        var summary = Models.AlbumSnapshot.From(new Models.Album(id, "Rumours")
        {
            Artist = "Fleetwood Mac",
            MediaPoolId = poolId,
            DirectoryPath = "Fleetwood Mac/Rumours"
        });

        return (summary, hydrated);
    }

    private static IServiceScopeFactory ScopeFactoryReturning(IAlbumStoreDouble repository)
    {
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(IAlbumReader)).Returns(repository);
        provider.GetService(typeof(IAlbumWriter)).Returns(repository);
        var scope = Substitute.For<IServiceScope>();
        scope.ServiceProvider.Returns(provider);
        var factory = Substitute.For<IServiceScopeFactory>();
        factory.CreateScope().Returns(scope);
        return factory;
    }

    // A stand-in for one of the album's own contributed tools (Merge, Fix durations), carrying a declared Order.
    private sealed class RecordingAlbumAction(string label, int order) : IAlbumContextAction
    {
        public string Label => label;

        public IconDescriptor? IconKind => null;

        public int Order => order;

        public bool CanExecute(AlbumContextInfo album) => true;

        public void Execute(AlbumContextInfo album)
        {
        }
    }

    // A stand-in for whatever another plugin contributes; the album plugin must work the same for any of them.
    private sealed class RecordingCollectionAction : ICollectionContextAction
    {
        public CollectionContextInfo? Received { get; private set; }

        public string Label => "Do the thing…";

        public IconDescriptor? IconKind => null;

        public bool CanExecute(TrackCollection collection) => true;

        public Task ExecuteAsync(CollectionContextInfo context)
        {
            Received = context;
            return Task.CompletedTask;
        }
    }
}