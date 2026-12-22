// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Data;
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
        services.AddDbContext<AlbumContext>(o => o.UseSqlite(_connection).AddInterceptors(DatabaseGate));
        services.AddAlbumRepository();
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
            Dialogs,
            NullLogger<TrackListViewModel>.Instance);
    }

    public SyncBus Bus { get; } = new();

    // Parks the next database read until released, so a test can hold a reload mid-flight and act in the gap.
    public DatabaseGate DatabaseGate { get; } = new();

    public IEditorDialogs Dialogs { get; } = Substitute.For<IEditorDialogs>();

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
        var summary = await SeedAlbumAsync(trackCount);
        Vm.ShowCollection(summary, null);

        return (Models.Album)Vm.SelectedTrackCollection!;
    }

    // Seeds an album like SeedAndOpenAlbumAsync but leaves it unopened, returning the track-less summary the
    // host passes to ShowCollection. The store's cache is already warm for it.
    public async Task<Models.Album> SeedAlbumAsync(int trackCount = 3, string name = "Old Album")
    {
        var album = new Models.Album(name, "Old Artist", 2000)
        {
            DirectoryPath = $"Old Artist/{name}"
        };
        for (var i = 1; i <= trackCount; i++)
        {
            album.Tracks.Add(new Models.AlbumTrack($"Old Artist/{name}/{i:D2}.flac")
            {
                AlbumId = album.Id,
                Name = $"Track {i}",
                Index = i,
                DiscNumber = 1
            });
        }

        using (var scope = _provider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAlbumWriter>().AddOrUpdateAsync(album);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>().SaveChangesAsync();
        }

        var summary = new Models.Album(album.Id, album.Name)
        {
            Artist = album.Artist,
            Year = album.Year,
            DirectoryPath = album.DirectoryPath
        };
        Bus.Publish(new AlbumGridBatchLoadedEvent([Models.AlbumSnapshot.From(summary)], true, true));

        await Store.GetHydratedItemAsync(album.CollectionId);
        return summary;
    }

    // Persists one more track into the album and publishes the AlbumUpdatedEvent the scanner publishes when a
    // rescan finds a new file — the exact sequence "copy a file into the album folder, then Rescan album".
    public async Task RescanAddsTrackAsync(Models.Album album, string fileName)
    {
        Models.Album? rescanned;
        using (var scope = _provider.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IAlbumWriter>();
            rescanned = await repository.GetTrackedAlbumByIdAsync(album.Id);
            rescanned!.Tracks.Add(new Models.AlbumTrack($"{rescanned.DirectoryPath}/{fileName}")
            {
                AlbumId = album.Id,
                Name = Path.GetFileNameWithoutExtension(fileName),
                Index = rescanned.Tracks.Count + 1,
                DiscNumber = 1
            });
            await repository.AddOrUpdateAsync(rescanned);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>().SaveChangesAsync();
        }

        Bus.Publish(new AlbumUpdatedEvent(Models.AlbumSnapshot.From(rescanned)));
    }

    // Adds a track straight to the database and tells nobody. That is the state the store is in whenever its
    // own eviction has not run yet: it and the view model sit on separate bus queues (keyed by subscriber
    // instance), so for one event there is no ordering between them.
    public async Task<Models.Album> AddTrackToDatabaseAsync(Models.Album album, string fileName)
    {
        using var scope = _provider.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IAlbumWriter>();
        var stored = await repository.GetTrackedAlbumByIdAsync(album.Id);
        stored!.Tracks.Add(new Models.AlbumTrack($"{stored.DirectoryPath}/{fileName}")
        {
            AlbumId = album.Id,
            Name = Path.GetFileNameWithoutExtension(fileName),
            Index = stored.Tracks.Count + 1,
            DiscNumber = 1
        });
        await repository.AddOrUpdateAsync(stored);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>().SaveChangesAsync();
        return stored;
    }

    // The AlbumUpdatedEvent a rescan publishes when a file was REPLACED rather than added — the user swapped
    // one encoding of a track for another. Adds then prunes, exactly as AlbumCommandHandler.RescanAlbumAsync
    // does, so the album ends up with the same track count and a different track in it.
    public async Task RescanReplacesLastTrackAsync(Models.Album album, string fileName)
    {
        Models.Album? rescanned;
        using (var scope = _provider.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IAlbumWriter>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>();
            rescanned = await repository.GetTrackedAlbumByIdAsync(album.Id);
            var replaced = rescanned!.Tracks.OrderBy(t => t.Index).Last();
            rescanned.Tracks.Add(new Models.AlbumTrack($"{rescanned.DirectoryPath}/{fileName}")
            {
                AlbumId = album.Id,
                Name = Path.GetFileNameWithoutExtension(fileName),
                Index = replaced.Index,
                DiscNumber = replaced.DiscNumber
            });
            await repository.AddOrUpdateAsync(rescanned);
            await unitOfWork.SaveChangesAsync();

            var onDisk = rescanned.Tracks
                .Where(t => t.FilePath != replaced.FilePath)
                .Select(t => t.FilePath)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            await repository.RemoveStaleTracksAsync(album.Id, onDisk);
            await unitOfWork.SaveChangesAsync();

            rescanned = await repository.GetTrackedAlbumByIdAsync(album.Id);
        }

        Bus.Publish(new AlbumUpdatedEvent(Models.AlbumSnapshot.From(rescanned!)));
    }

    // Puts the open album into the state it is in immediately after a metadata save commits: the editor is
    // active and its baseline is captured at the just-saved values (and the current, pre-move track paths).
    // This is the exact precondition under which a background relocation then lands.
    public void EnterEditModeAtSavedBaseline()
    {
        var album = (Models.Album)Vm.SelectedTrackCollection!;
        var session = Vm.Editor.EditSession;
        session.Begin(album.Name, album.Artist, album.Year.ToString());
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
        var trackIdentifier = Substitute.For<ITrackIdentifier>();
        var albumEditStore = Substitute.For<IAlbumEditStore>();
        var fingerprintCoordinator = Substitute.For<ITrackFingerprintCoordinator>();
        var workflowEngine = Substitute.For<IWorkflowEngine>();
        var folderSync = Substitute.For<IAlbumFolderSyncService>();
        var saveCoordinator = Substitute.For<IAlbumSaveCoordinator>();
        var audioPlay = Substitute.For<IAudioPlayService>();
        var sidecar = Substitute.For<ISidecarService>();
        var stateLoader = new EditorStateLoader(MediaPool, sidecar, fingerprintCoordinator);

        return host => new AlbumMetadataEditorViewModel(
            host,
            (h, s) => new TrackFingerprintViewModel(
                h, s, dispatcher, MediaPool, fingerprintCoordinator, trackIdentifier, Dialogs,
                NullLogger<TrackFingerprintViewModel>.Instance),
            (h, s) => new AlbumPersistenceViewModel(
                h, s, albumEditStore, Dialogs,
                new AlbumSaveCommand(
                    Dialogs, stateLoader, saveCoordinator, audioPlay,
                    new AlbumRelocationPlanner(MediaPool), new AlbumRelocationSubmitter(MediaPool, workflowEngine)),
                new WriteTagsCommand(Dialogs, workflowEngine),
                new SyncFilenamesCommand(
                    Dialogs, MediaPool, folderSync, audioPlay, albumEditStore, Bus)),
            Dialogs,
            stateLoader);
    }
}