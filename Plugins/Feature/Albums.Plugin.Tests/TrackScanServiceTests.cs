// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Albums.Plugin.Events;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.MediaLibrary;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using AlbumContext = Albums.Plugin.Data.Repository.AlbumContext;
using AlbumRepository = Albums.Plugin.Data.Repository.AlbumRepository;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using AlbumSidecar = Albums.Plugin.Metadata.AlbumSidecar;
using ISidecarService = Albums.Plugin.Metadata.ISidecarService;
using TagLibTagReader = Albums.Plugin.Metadata.TagLibTagReader;
using ScanProgressReporter = Albums.Plugin.MediaScan.ScanProgressReporter;
using TrackSidecar = Albums.Plugin.Metadata.TrackSidecar;
using TrackScanService = Albums.Plugin.MediaScan.TrackScanService;

namespace Albums.Plugin.Tests;

// Integration harness for the directory-walking scan pipeline (TrackScanService): real WAV files
// on disk + a real TagLib reader + a real SQLite AlbumRepository. ISidecarService is substituted so
// each test controls whether a sidecar exists (sidecar is authoritative; tags are the fallback).
public sealed class TrackScanServiceTests : IDisposable
{
    // Mirrors production: EnsureAlbumSidecarAsync writes a sidecar (tag-majority-voted) and
    // ResolveAlbumAsync reads it back. The substitute persists writes so that round-trip works.
    private readonly Dictionary<string, AlbumSidecar> _albumSidecars = [];
    private readonly SyncBus _bus = new();
    private readonly SqliteConnection _connection;
    private readonly List<string> _errors = [];
    private readonly List<(string Name, MediaScanItemStatus Status)> _found = [];
    private readonly ILoudnessService _loudness = Substitute.For<ILoudnessService>();
    private readonly List<AlbumEntity> _newAlbums = [];
    private readonly DbContextOptions<AlbumContext> _options;
    private readonly MediaPool _pool;
    private readonly string _root;
    private readonly ISidecarService _sidecars = Substitute.For<ISidecarService>();

    // Stand-ins for what the scan coordinator wires up in production: the per-file progress tick and
    // the per-track found callback.
    private int _filesProcessed;

    public TrackScanServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();
        _options = new DbContextOptionsBuilder<AlbumContext>().UseSqlite(_connection).Options;
        using var ctx = new AlbumContext(_options);
        ctx.Database.EnsureCreated();

        _root = Path.Combine(Path.GetTempPath(), $"aurena_scan_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
        _pool = new MediaPool
        {
            Id = MediaPoolId.Generate(),
            Name = "Test",
            RootPath = _root
        };

        // A scanned track always ends up with a sidecar (the scan writes a baseline from its tags), so
        // "present" is the default here; a test that needs one missing says so explicitly.
        _sidecars.Exists(Arg.Any<string>()).Returns(true);

        _sidecars.ReadAlbumAsync(Arg.Any<string>())
            .Returns(ci => _albumSidecars.GetValueOrDefault((string)ci[0]));
        _sidecars.When(s => s.WriteAlbumAsync(Arg.Any<string>(), Arg.Any<AlbumSidecar>()))
            .Do(ci => _albumSidecars[(string)ci[0]] = (AlbumSidecar)ci[1]);
    }

    public void Dispose()
    {
        _connection.Dispose();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    private TrackScanService NewService(TimeSpan? tagReadTimeout = null)
        => new(
            _sidecars,
            new TagLibTagReader { ReadTimeout = tagReadTimeout ?? TimeSpan.FromSeconds(10) },
            _loudness, _bus, NullLogger<TrackScanService>.Instance);

    private string TrackPath(string relativeDir, string fileName)
    {
        var dir = Path.Combine(_root, relativeDir.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, fileName);
    }

    private Task ScanAsync() => ScanAsync(CancellationToken.None);

    private async Task ScanAsync(
        CancellationToken ct, Action? onFileProcessed = null, TimeSpan? tagReadTimeout = null)
    {
        // One context shared by the repository (stages) and the unit of work (commits), mirroring how
        // a single DI scope wires them in production.
        await using var context = new AlbumContext(_options);
        var repo = new AlbumRepository(context);
        var reporter = new ScanProgressReporter(
            () =>
            {
                _filesProcessed++;
                onFileProcessed?.Invoke();
            },
            (_, track, status) => _found.Add((track.Name, status)));
        await NewService(tagReadTimeout).ScanDirectoryAsync(
            repo, new TestUnitOfWork(context), _pool, _root, _newAlbums, _errors, reporter, ct);
    }

    private async Task<List<AlbumEntity>> AlbumsInDbAsync()
    {
        await using var ctx = new AlbumContext(_options);
        return await new AlbumRepository(ctx).GetAllAlbumsAsync();
    }

    [Fact]
    public async Task Scan_TagDrivenAlbum_CreatesOneAlbumWithAllTracks()
    {
        // Arrange
        WavFixture.Write(TrackPath("Floyd/DSOTM", "01.wav"),
            "Speak to Me", "The Dark Side of the Moon", "Pink Floyd", 1, year: 1973);
        WavFixture.Write(TrackPath("Floyd/DSOTM", "02.wav"),
            "Breathe", "The Dark Side of the Moon", "Pink Floyd", 2, year: 1973);

        // Act
        await ScanAsync();

        // Assert
        var albums = await AlbumsInDbAsync();
        var album = Assert.Single(albums);
        Assert.Equal("The Dark Side of the Moon", album.Name);
        Assert.Equal("Pink Floyd", album.Artist);
        Assert.Equal(1973u, album.Year);
        Assert.Equal(2, album.Tracks.Count);
        Assert.Equal(["Speak to Me", "Breathe"],
            album.Tracks.OrderBy(t => t.Index).Select(t => t.Name).ToList());
        Assert.Empty(_errors);
        // The directory resolves to one album, saved once: a single Added event, no per-track Updated.
        Assert.Single(_bus.Published.OfType<AlbumAddedEvent>());
        Assert.Empty(_bus.Published.OfType<AlbumUpdatedEvent>());
        // Two files processed → two progress ticks; the found-list gets one Added row per track (by title).
        Assert.Equal(2, _filesProcessed);
        Assert.Equal(2, _found.Count);
        Assert.Contains(("Speak to Me", MediaScanItemStatus.Added), _found);
        Assert.Contains(("Breathe", MediaScanItemStatus.Added), _found);
    }

    [Fact]
    public async Task Scan_MultiTrackAlbum_ReportsOneFoundRowPerTrack()
    {
        // Arrange — two tracks in one album directory.
        WavFixture.Write(TrackPath("Floyd/DSOTM", "01.wav"),
            "Speak to Me", "The Dark Side of the Moon", "Pink Floyd", 1, year: 1973);
        WavFixture.Write(TrackPath("Floyd/DSOTM", "02.wav"),
            "Breathe", "The Dark Side of the Moon", "Pink Floyd", 2, year: 1973);

        // Act
        await ScanAsync();

        // Assert — the found-list gets one row per track (each named by its title), not one per album,
        // so the Scan tab lists individual files as they are found — the per-file granularity the loudness
        // pass already has. Order follows the directory walk, so assert as a set.
        Assert.Equal(2, _found.Count);
        Assert.Contains(("Speak to Me", MediaScanItemStatus.Added), _found);
        Assert.Contains(("Breathe", MediaScanItemStatus.Added), _found);
    }

    [Fact]
    public async Task Scan_AlbumSidecarPresent_TakesPrecedenceOverTags()
    {
        // Arrange — tags say one thing; the album sidecar (authoritative) says another.
        _albumSidecars[Path.Combine(_root, "Tagged", "Folder")] = new AlbumSidecar
        {
            ReleaseName = "Sidecar Name",
            ArtistName = "Sidecar Artist",
            ReleaseDate = "1990",
            MbReleaseGroupId = "rg-123",
            Genres = ["Jazz"]
        };
        WavFixture.Write(TrackPath("Tagged/Folder", "01.wav"),
            "Track One", "Tag Album", "Tag Artist", 1, year: 2001);

        // Act
        await ScanAsync();

        // Assert
        var album = Assert.Single(await AlbumsInDbAsync());
        Assert.Equal("Sidecar Name", album.Name);
        Assert.Equal("Sidecar Artist", album.Artist);
        Assert.Equal(1990u, album.Year);
        Assert.Equal("rg-123", album.MbReleaseGroupId);
        Assert.Contains("Jazz", album.Genres);
    }

    [Fact]
    public async Task Scan_NoTagsNoSidecar_FallsBackToFolderAndFileNames()
    {
        // Arrange — a valid but untagged file; only the folder layout carries identity.
        WavFixture.Write(TrackPath("The Beatles/Abbey Road", "untitled.wav"));

        // Act
        await ScanAsync();

        // Assert
        var album = Assert.Single(await AlbumsInDbAsync());
        Assert.Equal("Abbey Road", album.Name);
        Assert.Equal("The Beatles", album.Artist);
        var track = Assert.Single(album.Tracks);
        Assert.Equal("untitled", track.Name);
        Assert.True(track.Duration > TimeSpan.Zero);
    }

    // The scan pipeline is format-agnostic because TagLib's unified Tag is — nothing in it names a codec. AIFF
    // is the one format added in audio-format Step 1 whose bytes can be synthesised honestly, so it is the one
    // that can prove that here rather than by hand: three real files, one per AIFF flavour, read by the real
    // TagLib and stored by the real repository with no scan-pipeline change of any kind.
    [Theory]
    [InlineData("track.aiff", 16)]
    [InlineData("track.aif", 24)]
    public async Task Scan_AiffTrack_ImportsWithItsTagsAndDuration(string fileName, int bitsPerSample)
    {
        // Arrange
        AiffFixture.Write(TrackPath("Miles Davis/Kind of Blue", fileName),
            "So What", "Kind of Blue", "Miles Davis", 1, 1959, bitsPerSample);

        // Act
        await ScanAsync();

        // Assert
        var album = Assert.Single(await AlbumsInDbAsync());
        Assert.Equal("Kind of Blue", album.Name);
        Assert.Equal("Miles Davis", album.Artist);
        Assert.Equal(1959u, album.Year);
        var track = Assert.Single(album.Tracks);
        Assert.Equal("So What", track.Name);
        Assert.True(track.Duration > TimeSpan.Zero);
        Assert.Empty(_errors);
    }

    // AIFF-C is the AIFF flavour nothing in the stack can tag: TagLib rejects the body whatever the file is
    // called, so a `.aif` holding one is unreadable. It must cost that one file and nothing else — the album
    // still imports, and the reason reaches the Scan tab as a listed error rather than a lost directory.
    [Fact]
    public async Task Scan_FileTheTagReaderRefuses_IsReportedAndTheRestOfTheAlbumStillImports()
    {
        // Arrange
        AiffFixture.Write(TrackPath("Miles Davis/Kind of Blue", "01.aiff"),
            "So What", "Kind of Blue", "Miles Davis", 1, 1959);
        AiffFixture.WriteAiffC(TrackPath("Miles Davis/Kind of Blue", "02.aif"));

        // Act
        await ScanAsync();

        // Assert
        var album = Assert.Single(await AlbumsInDbAsync());
        var track = Assert.Single(album.Tracks);
        Assert.Equal("So What", track.Name);
        Assert.NotEmpty(_errors);
        Assert.All(_errors, error => Assert.Contains("02.aif", error));
    }

    // TTA is the format that proves the scan needs nothing but a reader: TagLibSharp ships none, so before
    // Albums.Plugin registered one every .tta failed here exactly as the AIFF-C above does. With the reader in
    // place the same format-agnostic pipeline imports it — and its duration is exact rather than estimated,
    // because TTA stores its sample count outright.
    [Theory]
    [InlineData(16)]
    [InlineData(24)]
    public async Task Scan_TtaTrack_ImportsWithItsTagsAndDuration(int bitsPerSample)
    {
        // Arrange
        TtaFixture.Write(TrackPath("Miles Davis/Kind of Blue", "track.tta"),
            "So What", "Kind of Blue", "Miles Davis", 1, 1959, bitsPerSample,
            duration: TimeSpan.FromSeconds(9));

        // Act
        await ScanAsync();

        // Assert
        var album = Assert.Single(await AlbumsInDbAsync());
        Assert.Equal("Kind of Blue", album.Name);
        Assert.Equal("Miles Davis", album.Artist);
        var track = Assert.Single(album.Tracks);
        Assert.Equal("So What", track.Name);
        Assert.Equal(TimeSpan.FromSeconds(9), track.Duration);
        Assert.Empty(_errors);
    }

    [Fact]
    public async Task Scan_MixedFormatAlbum_KeepsEveryFormatInOneAlbum()
    {
        // Arrange — the shape a real library has after a format change mid-collection.
        WavFixture.Write(TrackPath("Miles Davis/Kind of Blue", "01.wav"),
            "So What", "Kind of Blue", "Miles Davis", 1, year: 1959);
        AiffFixture.Write(TrackPath("Miles Davis/Kind of Blue", "02.aiff"),
            "Freddie Freeloader", "Kind of Blue", "Miles Davis", 2, 1959);
        TtaFixture.Write(TrackPath("Miles Davis/Kind of Blue", "03.tta"),
            "Blue in Green", "Kind of Blue", "Miles Davis", 3, 1959);

        // Act
        await ScanAsync();

        // Assert
        var album = Assert.Single(await AlbumsInDbAsync());
        Assert.Equal(["So What", "Freddie Freeloader", "Blue in Green"],
            album.Tracks.OrderBy(t => t.Index).Select(t => t.Name).ToList());
        Assert.Empty(_errors);
    }

    [Fact]
    public async Task Scan_NestedArtists_CreatesSeparateAlbums()
    {
        // Arrange
        WavFixture.Write(TrackPath("ArtistA/Album1", "01.wav"),
            "A1", "Album One", "Artist A", 1);
        WavFixture.Write(TrackPath("ArtistA/Album1", "02.wav"),
            "A2", "Album One", "Artist A", 2);
        WavFixture.Write(TrackPath("ArtistB/Album2", "01.wav"),
            "B1", "Album Two", "Artist B", 1);

        // Act
        await ScanAsync();

        // Assert
        var albums = await AlbumsInDbAsync();
        Assert.Equal(2, albums.Count);
        Assert.Equal(2, albums.Single(a => a.Name == "Album One").Tracks.Count);
        Assert.Single(albums.Single(a => a.Name == "Album Two").Tracks);
        Assert.Equal(2, _bus.Published.OfType<AlbumAddedEvent>().Count());
    }

    [Fact]
    public async Task Rescan_SameFiles_DoesNotDuplicateTracks_NorRepublishUnchanged()
    {
        // Arrange
        WavFixture.Write(TrackPath("Artist/Album", "01.wav"),
            "One", "An Album", "An Artist", 1);
        WavFixture.Write(TrackPath("Artist/Album", "02.wav"),
            "Two", "An Album", "An Artist", 2);

        // Act — two full scan passes (each a fresh repo/context, as in production).
        await ScanAsync();
        await ScanAsync();

        // Assert — the album is created once and tracks aren't duplicated, and because the second pass
        // changed nothing it republishes nothing: a clean re-scan stays silent (no found-list noise).
        var album = Assert.Single(await AlbumsInDbAsync());
        Assert.Equal(2, album.Tracks.Count);
        Assert.Single(_bus.Published.OfType<AlbumAddedEvent>());
        Assert.Empty(_bus.Published.OfType<AlbumUpdatedEvent>());
    }

    [Fact]
    public async Task Rescan_AlbumSidecarWithoutADate_KeepsTheAlbumYear()
    {
        // Arrange — the first scan stores the year from the album sidecar.
        var albumDirectory = Path.Combine(_root, "Tagged", "Folder");
        _albumSidecars[albumDirectory] = new AlbumSidecar
        {
            ReleaseName = "Sidecar Name",
            ReleaseDate = "1990"
        };
        WavFixture.Write(TrackPath("Tagged/Folder", "01.wav"), "Track One", "Tag Album", "Tag Artist", 1);
        await ScanAsync();

        // Act — the sidecar loses its date (hand-edited, or rebuilt from untagged files), then a rescan.
        _albumSidecars[albumDirectory] = new AlbumSidecar
        {
            ReleaseName = "Sidecar Name"
        };
        await ScanAsync();

        // Assert
        var album = Assert.Single(await AlbumsInDbAsync());
        Assert.Equal(1990u, album.Year);
    }

    [Fact]
    public async Task Rescan_ChangedTag_RepublishesAlbumUpdated()
    {
        // Arrange — first scan establishes the album.
        var track = TrackPath("Artist/Album", "01.wav");
        WavFixture.Write(track, "One", "An Album", "An Artist", 1);
        await ScanAsync();

        // Act — the track's title genuinely changes, then a second scan picks it up.
        WavFixture.Write(track, "One (Remastered)", "An Album", "An Artist", 1);
        await ScanAsync();

        // Assert — the real change is republished so the scan found-list surfaces it as Updated.
        var album = Assert.Single(await AlbumsInDbAsync());
        Assert.Equal("One (Remastered)", Assert.Single(album.Tracks).Name);
        Assert.Single(_bus.Published.OfType<AlbumAddedEvent>());
        Assert.Single(_bus.Published.OfType<AlbumUpdatedEvent>());
    }

    [Fact]
    public async Task Rescan_UnchangedFile_SkipsThePerTrackTagAndSidecarRead()
    {
        // Arrange — first scan establishes the track (and stamps its file signature).
        var track = TrackPath("Artist/Album", "01.wav");
        WavFixture.Write(track, "One", "An Album", "An Artist", 1);
        await ScanAsync();

        // Act — a second scan of the untouched file. Clear the recorded calls so we only see the re-scan's.
        _sidecars.ClearReceivedCalls();
        await ScanAsync();

        // Assert — the signature still matches, so the walk returns before the per-track sidecar read (and,
        // with it, the TagLib parse): a clean re-scan does no per-file work. This is the optimisation.
        await _sidecars.DidNotReceive().ReadAsync(track);
    }

    [Fact]
    public async Task Rescan_UnchangedFileWhoseSidecarIsMissing_WritesTheBaselineBackFromTheTags()
    {
        // The sidecar is the authoritative metadata store, so a rescan is what has to put a missing one
        // back — deleted by hand, or never written because the file carried no tags when it was first
        // scanned. The file itself never changes again, so skipping it on the unchanged-file fast path
        // would leave the sidecar missing forever, however many times the album is rescanned. (The album
        // sidecar is already restored this way, which is why album.json comes back and these did not.)
        var track = TrackPath("Artist/Album", "01.wav");
        WavFixture.Write(track, "One", "An Album", "An Artist", 1);
        await ScanAsync();

        // Act — the audio file is untouched, but its sidecar has gone.
        _sidecars.Exists(track).Returns(false);
        _sidecars.ClearReceivedCalls();
        await ScanAsync();

        // Assert — the fast path stands aside and the baseline is rewritten from the file's tags.
        await _sidecars.Received().WriteAsync(track, Arg.Is<TrackSidecar>(sc =>
            sc.Title == "One" && sc.TrackNumber == 1));
    }

    [Fact]
    public async Task Scan_NoAlbumSidecar_WritesOneWithMajorityVotedMetadata()
    {
        // Arrange — ReadAlbumAsync returns null (NSubstitute default), so EnsureAlbumSidecar writes.
        WavFixture.Write(TrackPath("Band/Record", "01.wav"),
            "One", "Greatest Hits", "The Band", 1, year: 1985, genres: ["Rock"]);
        WavFixture.Write(TrackPath("Band/Record", "02.wav"),
            "Two", "Greatest Hits", "The Band", 2, year: 1985, genres: ["Rock"]);

        // Act
        await ScanAsync();

        // Assert
        await _sidecars.Received().WriteAlbumAsync(
            Arg.Is<string>(p => p.EndsWith(Path.Combine("Band", "Record"))),
            Arg.Is<AlbumSidecar>(s =>
                s.ReleaseName == "Greatest Hits" &&
                s.ArtistName == "The Band" &&
                s.ReleaseDate == "1985"));
    }

    [Fact]
    public async Task Scan_FileWithReplayGainTags_WritesTheLoudnessFromTheTags()
    {
        // Arrange — a real file carrying REPLAYGAIN_* tags, read by the real TagLib reader.
        WavFixture.Write(TrackPath("Artist/Album", "01.wav"),
            "One", "An Album", "An Artist", 1,
            replayGainTrackGain: -6.5, replayGainTrackPeak: 0.98,
            replayGainAlbumGain: -4.2, replayGainAlbumPeak: 1.01);

        // Act
        await ScanAsync();

        // Assert — the free path stored the tag-derived measurement against the album source.
        await _loudness.Received(1).SetLoudnessAsync(
            AlbumFacetMapper.Source,
            Arg.Any<TrackId>(),
            Arg.Is<Loudness>(l =>
                l.TrackGainDb == -6.5 && l.AlbumGainDb == -4.2 &&
                l.TrackPeak == 0.98 && l.AlbumPeak == 1.01));
    }

    [Fact]
    public async Task Scan_FileWithoutReplayGainTags_LeavesLoudnessUnanalysed()
    {
        // Arrange — a normally-tagged file with no ReplayGain data.
        WavFixture.Write(TrackPath("Artist/Album", "01.wav"), "One", "An Album", "An Artist", 1);

        // Act
        await ScanAsync();

        // Assert — no measurement, so nothing is written and the track stays unanalysed.
        await _loudness.DidNotReceive().SetLoudnessAsync(
            Arg.Any<SourceId>(), Arg.Any<TrackId>(), Arg.Any<Loudness>());
    }

    [Fact]
    public async Task Rescan_UnchangedReplayGain_DoesNotRewriteLoudness()
    {
        // Arrange — first scan stores the measurement; the cache now reports it back on the second pass.
        WavFixture.Write(TrackPath("Artist/Album", "01.wav"),
            "One", "An Album", "An Artist", 1,
            replayGainTrackGain: -6.5, replayGainTrackPeak: 0.98,
            replayGainAlbumGain: -4.2, replayGainAlbumPeak: 1.01);
        await ScanAsync();
        var stored = new Loudness(-6.5, -4.2, 0.98, 1.01, -11.5, -18.0, LoudnessOrigin.ReplayGainTag);
        _loudness.GetLoudness(AlbumFacetMapper.Source, Arg.Any<TrackId>()).Returns(stored);

        // Act — a second scan of the same, unchanged file.
        await ScanAsync();

        // Assert — still just the one write from the first pass; the re-scan is silent.
        await _loudness.Received(1).SetLoudnessAsync(
            Arg.Any<SourceId>(), Arg.Any<TrackId>(), Arg.Any<Loudness>());
    }

    [Fact]
    public async Task Scan_CancelledWhileReadingTags_StopsWithoutReportingATimeout()
    {
        // Arrange — the user cancels as the first file starts; that is not a slow file.
        WavFixture.Write(TrackPath("Artist/Album", "01.wav"), "One", "An Album", "An Artist", 1);
        WavFixture.Write(TrackPath("Artist/Album", "02.wav"), "Two", "An Album", "An Artist", 2);
        using var cancellation = new CancellationTokenSource();

        // Act
        await ScanAsync(cancellation.Token, onFileProcessed: cancellation.Cancel);

        // Assert
        Assert.Empty(_errors);
        Assert.Empty(_found);
    }

    [Fact]
    public async Task Scan_TagReadThatNeverReturns_IsAbandonedAfterTheTimeoutAndReported()
    {
        // Arrange — a FIFO with no writer blocks TagLib in open(), standing in for a stalled network mount.
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var stalled = TrackPath("Artist/Album", "01.wav");
        using (var mkfifo = System.Diagnostics.Process.Start("mkfifo", stalled))
        {
            await mkfifo.WaitForExitAsync();
        }

        // Act
        var scan = ScanAsync(CancellationToken.None, tagReadTimeout: TimeSpan.FromMilliseconds(200));
        var finished = await Task.WhenAny(scan, Task.Delay(TimeSpan.FromSeconds(10))) == scan;

        // Assert
        await using (new FileStream(stalled, FileMode.Open, FileAccess.Write))
        {
            Assert.True(finished, "the scan is still waiting on a read that never returns");
        }

        await scan;
        Assert.Contains(_errors, error => error.Contains("Timed out reading tags") && error.Contains("01.wav"));
    }

    // Commits the same context the repository stages onto, standing in for the DI-provided
    // IUnitOfWork<AlbumContext> (whose implementation is internal to Aurena.Infrastructure).
    private sealed class TestUnitOfWork(AlbumContext context) : IUnitOfWork<AlbumContext>
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
            => context.SaveChangesAsync(cancellationToken);
    }
}