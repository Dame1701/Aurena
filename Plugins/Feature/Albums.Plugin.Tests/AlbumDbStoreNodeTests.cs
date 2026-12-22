// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using System.Collections.Immutable;
using System.Text.Json;
using Albums.Plugin.Albums;
using Albums.Plugin.Events;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Testing;
using Aurena.Workflow.Abstractions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using AlbumContext = Albums.Plugin.Data.Repository.AlbumContext;
using AlbumRepository = Albums.Plugin.Data.Repository.AlbumRepository;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using AlbumSidecar = Albums.Plugin.Metadata.AlbumSidecar;
using ISidecarService = Albums.Plugin.Metadata.ISidecarService;

namespace Albums.Plugin.Tests;

// AlbumDbStoreNode is the first node of a producing workflow (§9.3): it stakes the folder + sidecar + DB
// placeholder before any audio lands, so a scan running mid-rip updates that row instead of creating a
// duplicate album for the same directory. Real SQLite + real AlbumRepository (the anti-duplicate claim is a
// property of the (MediaPoolId, DirectoryPath) lookup, so faking the repo would fake away the thing under test).
public sealed class AlbumDbStoreNodeTests : IDisposable
{
    private const string DirRelative = "Pink Floyd/Animals";

    // The workflow promises these two tracks; encode will produce files of exactly these names.
    private static readonly ImmutableArray<AlbumDbStoreTrack> Claimed =
    [
        new(1, 1, "Pigs on the Wing", "01 - Pigs on the Wing.flac", TimeSpan.FromMinutes(1.4)),
        new(2, 1, "Dogs", "02 - Dogs.flac", TimeSpan.FromMinutes(17))
    ];

    private readonly AlbumId _albumId = AlbumId.Generate();

    private readonly Dictionary<string, AlbumSidecar> _albumSidecars = [];
    private readonly SyncBus _bus = new();
    private readonly SqliteConnection _connection;
    private readonly IMediaPoolService _mediaPools = Substitute.For<IMediaPoolService>();
    private readonly DbContextOptions<AlbumContext> _options;
    private readonly MediaPool _pool;
    private readonly string _root;
    private readonly ISidecarService _sidecars = Substitute.For<ISidecarService>();

    public AlbumDbStoreNodeTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();
        _options = new DbContextOptionsBuilder<AlbumContext>().UseSqlite(_connection).Options;
        using var ctx = new AlbumContext(_options);
        ctx.Database.EnsureCreated();

        _root = Path.Combine(Path.GetTempPath(), $"aurena-dbstore-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
        _pool = new MediaPool
        {
            Id = MediaPoolId.Generate(),
            Name = "Test",
            RootPath = _root
        };

        _mediaPools.GetById(_pool.Id).Returns(_pool);
        _mediaPools.Resolve(_pool.Id, Arg.Any<string>())
            .Returns(ci => Path.Combine(_root, ((string)ci[1]).Replace('/', Path.DirectorySeparatorChar)));

        _sidecars.When(s => s.WriteAlbumAsync(Arg.Any<string>(), Arg.Any<AlbumSidecar>()))
            .Do(ci => _albumSidecars[(string)ci[0]] = (AlbumSidecar)ci[1]);
    }

    private string AbsoluteDir => Path.Combine(_root, DirRelative.Replace('/', Path.DirectorySeparatorChar));

    public void Dispose()
    {
        _connection.Dispose();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    private AlbumDbStoreNode CreateBoundNode(AlbumContext context)
    {
        var repository = new AlbumRepository(context);
        var node = new AlbumDbStoreNode(
            repository, repository, new TestUnitOfWork(context), _mediaPools, _sidecars, _bus,
            NullLogger<AlbumDbStoreNode>.Instance);
        ((IParameterisedWorkflowNode)node).BindParameters(JsonSerializer.Serialize(
            new AlbumDbStoreNodeParameters(
                _albumId, _pool.Id, DirRelative, "Animals", "Pink Floyd", 1977, "mb-1", Claimed)));
        return node;
    }

    private async Task<WorkflowOutcome> RunAsync()
    {
        await using var context = new AlbumContext(_options);
        return await CreateBoundNode(context).StartAsync(new NoopContext(), CancellationToken.None);
    }

    private async Task RollbackAsync()
    {
        await using var context = new AlbumContext(_options);
        await CreateBoundNode(context).RollbackAsync(new NoopContext(), CancellationToken.None);
    }

    private async Task<List<AlbumEntity>> AllAlbumsAsync()
    {
        await using var ctx = new AlbumContext(_options);
        return await new AlbumRepository(ctx).GetAllAlbumsAsync();
    }

    [Fact]
    public async Task StartAsync_CreatesTheFolder_Sidecar_AndPlaceholderRow()
    {
        var outcome = await RunAsync();

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        Assert.True(Directory.Exists(AbsoluteDir));

        var sidecar = Assert.Contains(AbsoluteDir, _albumSidecars);
        Assert.Equal("Animals", sidecar.ReleaseName);
        Assert.Equal("Pink Floyd", sidecar.ArtistName);
        Assert.Equal("1977", sidecar.ReleaseDate);
        Assert.Equal(Claimed.Length, sidecar.TotalTracks);

        var album = Assert.Single(await AllAlbumsAsync());
        Assert.Equal("Animals", album.Name);
        // The claim itself: the same key a scan resolves an album by.
        Assert.Equal(_pool.Id, album.MediaPoolId);
        Assert.Equal(DirRelative, album.DirectoryPath);
    }

    [Fact]
    public async Task StartAsync_PublishesAlbumAdded_SoCachesPickUpThePlaceholder()
    {
        await RunAsync();

        var added = Assert.Single(_bus.Published.OfType<AlbumAddedEvent>());
        Assert.Equal("Animals", added.Album.Name);
    }

    [Fact]
    public async Task StartAsync_RunTwice_ClaimsOnlyOneAlbum()
    {
        await RunAsync();
        var outcome = await RunAsync(); // the resumed workflow re-runs the node

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        Assert.Single(await AllAlbumsAsync());
        // The adopted row is not re-announced — only a genuinely new placeholder publishes.
        Assert.Single(_bus.Published.OfType<AlbumAddedEvent>());
    }

    [Fact]
    public async Task StartAsync_AdoptsAnAlbumAScanAlreadyCreated_ForTheSameFolder()
    {
        // A scan reached the folder first and made its own row on the same (pool, directory) key.
        await using (var seed = new AlbumContext(_options))
        {
            var scanned = new AlbumEntity("Animals", "Pink Floyd", 1977)
            {
                MediaPoolId = _pool.Id,
                DirectoryPath = DirRelative,
                DateAdded = DateTime.Now
            };
            await new AlbumRepository(seed).AddOrUpdateAsync(scanned);
            await seed.SaveChangesAsync();
        }

        var outcome = await RunAsync();

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        Assert.Single(await AllAlbumsAsync()); // no duplicate — this is the point of §9.3
    }

    [Fact]
    public async Task StartAsync_MediaPoolGone_Faults()
    {
        _mediaPools.GetById(_pool.Id).Returns((MediaPool?)null);

        Assert.Equal(WorkflowOutcome.Faulted, await RunAsync());
    }

    [Fact]
    public async Task RollbackAsync_RemovesTheEmptyPlaceholder_AndItsFolder()
    {
        await RunAsync();

        await RollbackAsync();

        Assert.Empty(await AllAlbumsAsync());
        Assert.False(Directory.Exists(AbsoluteDir));
        Assert.Single(_bus.Published.OfType<AlbumRemovedEvent>());
    }

    [Fact]
    public async Task StartAsync_ClaimsTheTrackRows_SoWriteTagsHasSomethingToIterate()
    {
        await RunAsync();

        var album = Assert.Single(await AllAlbumsAsync());
        Assert.Equal(_albumId, album.Id); // the submitter's id — write-tags names this same album
        Assert.Equal(Claimed.Length, album.Tracks.Count);
        Assert.Equal(
            Claimed.Select(t => $"{DirRelative}/{t.FileName}").OrderBy(p => p),
            album.Tracks.Select(t => t.FilePath).OrderBy(p => p));
    }

    [Fact]
    public async Task RollbackAsync_KeepsTheAlbum_WhenAudioActuallyLanded()
    {
        await RunAsync();

        // Encode published a real file before the workflow faulted — the user has something playable, so the
        // claim is no longer ours to take back. (The DB rows alone prove nothing: this node created them.)
        await File.WriteAllTextAsync(Path.Combine(AbsoluteDir, Claimed[0].FileName), "flac");

        await RollbackAsync();

        Assert.Single(await AllAlbumsAsync());
        Assert.True(Directory.Exists(AbsoluteDir));
        Assert.Empty(_bus.Published.OfType<AlbumRemovedEvent>());
    }

    private sealed class NoopContext : IWorkflowNodeContext
    {
        public WorkflowId WorkflowId => default;

        public void ReportProgress(WorkflowNodeProgress progress)
        {
        }
    }

    // Commits the same context the repository stages onto (IUnitOfWork's impl is internal to Infrastructure).
    private sealed class TestUnitOfWork(AlbumContext context) : IUnitOfWork<AlbumContext>
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
            => context.SaveChangesAsync(cancellationToken);
    }
}