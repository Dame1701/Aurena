// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Albums.Plugin.Events;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Metadata;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Extensibility;
using Aurena.Infrastructure.Data;
using Aurena.Testing;
using Aurena.UI;
using Aurena.UI.TrackList;
using Aurena.Workflow.Abstractions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using AlbumContext = Albums.Plugin.Data.Repository.AlbumContext;
using AlbumRepository = Albums.Plugin.Data.Repository.AlbumRepository;
using IAlbumRepository = Albums.Plugin.Data.Repository.IAlbumRepository;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tests;

// Constructs a real TrackListViewModel over a synchronous bus, an inline dispatcher and an in-memory
// SQLite-backed AlbumTrackStore, so behaviour reachable from the bus (album open, OnAlbumUpdated) can be
// asserted through the actual view model rather than an extracted helper. The editor and its persistence
// stack are built for real from substituted leaf services — the tests never drive the save/scan commands,
// so those collaborators only need to exist, not behave.
internal sealed class TrackListViewModelHarness : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;

    public TrackListViewModelHarness(TrackContextActions? contextActions = null)
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<AlbumContext>(o => o.UseSqlite(_connection));
        services.AddScoped<IAlbumRepository, AlbumRepository>();
        services.AddUnitOfWork<AlbumContext>();
        _provider = services.BuildServiceProvider();

        using (var scope = _provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<AlbumContext>().Database.EnsureCreated();
        }

        var scopeFactory = _provider.GetRequiredService<IServiceScopeFactory>();
        Store = new AlbumTrackStore(Bus, MediaPool, scopeFactory);

        Vm = new TrackListViewModel(
            Bus,
            Substitute.For<IAudioPlayService>(),
            new ImmediateDispatcher(),
            contextActions ?? new TrackContextActions([]),
            BuildGridItemFactory(scopeFactory),
            MediaPool,
            Substitute.For<ISidecarService>(),
            Substitute.For<IRatingService>(),
            Substitute.For<IFavouriteService>(),
            Loudness,
            Store,
            Substitute.For<IBadgeRegistry>(),
            BuildEditorFactory(),
            NullLogger<TrackListViewModel>.Instance);
    }

    public SyncBus Bus { get; } = new();

    public IMediaPoolService MediaPool { get; } = Substitute.For<IMediaPoolService>();

    public ILoudnessService Loudness { get; } = Substitute.For<ILoudnessService>();

    public AlbumTrackStore Store { get; }

    public TrackListViewModel Vm { get; }

    public void Dispose()
    {
        Vm.Dispose();
        _provider.Dispose();
        _connection.Dispose();
    }

    // Seeds a full album into the DB, tells the store about its (track-less) summary, then opens it in the
    // list. Pre-warming the hydration cache is what makes ShowCollection's fire-and-forget LoadTracksAsync
    // complete inline (the cache hit returns synchronously, so the inline dispatcher runs it to completion
    // before this returns) — the open album is fully populated when the task completes.
    public async Task<Models.Album> SeedAndOpenAlbumAsync(int trackCount = 3)
    {
        var album = new Models.Album("Old Album", "Old Artist", 2000)
        {
            DirectoryPath = "Old Artist/Old Album"
        };
        for (var i = 1; i <= trackCount; i++)
        {
            album.Tracks.Add(new Models.AlbumTrack($"Old Artist/Old Album/{i:D2}.flac")
            {
                AlbumId = album.Id,
                Name = $"Track {i}",
                Index = i,
                DiscNumber = 1
            });
        }

        using (var scope = _provider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAlbumRepository>().AddOrUpdateAsync(album);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>().SaveChangesAsync();
        }

        var summary = new Models.Album(album.Id, album.Name)
        {
            Artist = album.Artist,
            Year = album.Year,
            DirectoryPath = album.DirectoryPath
        };
        Bus.Publish(new AlbumsAddedEvent([Models.AlbumSnapshot.From(summary)], true, true));

        await Store.GetHydratedItemAsync(album.CollectionId);
        Vm.ShowCollection(summary, null);

        return (Models.Album)Vm.SelectedTrackCollection!;
    }

    // Puts the open album into the state it is in immediately after a metadata save commits: the editor is
    // active and its baseline is captured at the just-saved values (and the current, pre-move track paths).
    // This is the exact precondition under which a background relocation then lands.
    public void EnterEditModeAtSavedBaseline()
    {
        var album = (Models.Album)Vm.SelectedTrackCollection!;
        var session = Vm.Editor.EditSession;
        session.EditCollectionName = album.Name;
        session.EditCollectionArtist = album.Artist;
        session.EditCollectionYear = album.Year.ToString();
        session.IsActive = true;
        foreach (var vm in Vm.Tracks)
        {
            vm.ResetEditFields();
        }

        session.CaptureOriginals(album.Name, album.Artist, album.Year.ToString());
        session.SubscribeAll();
    }

    // The AlbumUpdatedEvent a completed relocation publishes: the same album/track ids, but every track and
    // the album folder now at their new home (mirrors AlbumPointerFlipNode's SaveAlbumEditAsync snapshot).
    public static AlbumUpdatedEvent RelocatedEvent(Models.Album album, string newArtist, string newName)
    {
        var newDir = $"{newArtist}/{newName}";
        var relocated = new Models.Album(album.Id, newName)
        {
            Artist = newArtist,
            Year = album.Year,
            DirectoryPath = newDir
        };
        foreach (var track in album.Tracks)
        {
            relocated.Tracks.Add(new Models.AlbumTrack($"{newDir}/{Path.GetFileName(track.FilePath)}")
            {
                Id = track.Id,
                AlbumId = album.Id,
                Name = track.Name,
                Index = track.Index,
                DiscNumber = track.DiscNumber
            });
        }

        return new AlbumUpdatedEvent(Models.AlbumSnapshot.From(relocated));
    }

    private Func<Models.AlbumSnapshot, AlbumGridItemViewModel> BuildGridItemFactory(
        IServiceScopeFactory scopeFactory)
        => snapshot => new AlbumGridItemViewModel(
            Substitute.For<IAlbumArtworkCacheService>(),
            MediaPool,
            Bus,
            [],
            [],
            scopeFactory,
            Substitute.For<IWorkflowEngine>(),
            Substitute.For<IFolderContentRemover>(),
            snapshot);

    private Func<IAlbumEditorHost, AlbumMetadataEditorViewModel> BuildEditorFactory()
    {
        var dispatcher = new ImmediateDispatcher();
        var trackIdService = Substitute.For<ITrackIdentificationService>();
        var fingerprintCoordinator = Substitute.For<ITrackFingerprintCoordinator>();
        var dialogs = Substitute.For<IEditorDialogs>();
        var workflowEngine = Substitute.For<IWorkflowEngine>();
        var folderSync = Substitute.For<IAlbumFolderSyncService>();
        var saveCoordinator = Substitute.For<IAlbumSaveCoordinator>();
        var audioPlay = Substitute.For<IAudioPlayService>();
        var sidecar = Substitute.For<ISidecarService>();
        var stateLoader = new EditorStateLoader(MediaPool, sidecar, fingerprintCoordinator);

        return host => new AlbumMetadataEditorViewModel(
            host,
            (h, s) => new TrackFingerprintViewModel(
                h, s, dispatcher, MediaPool, fingerprintCoordinator, trackIdService),
            (h, s) => new AlbumPersistenceViewModel(
                h, s, trackIdService, stateLoader,
                (hh, ss, gate) => new AlbumSaveWorkflow(
                    hh, ss, gate, dialogs, stateLoader, saveCoordinator, audioPlay, MediaPool, workflowEngine, Bus),
                (hh, gate) => new WriteTagsWorkflow(hh, gate, dialogs, workflowEngine),
                (hh, ss) => new SyncFilenamesWorkflow(
                    hh, ss, dialogs, MediaPool, folderSync, audioPlay, trackIdService, Bus)));
    }
}