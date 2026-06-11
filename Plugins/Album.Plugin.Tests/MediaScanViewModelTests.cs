using Album.Plugin.Events;
using Album.Plugin.MediaScan;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using Audora.Testing;
using NSubstitute;
using AlbumEntity = Album.Plugin.Data.Models.Album;
using TrackEntity = Album.Plugin.Data.Models.AlbumTrack;

namespace Album.Plugin.Tests;

// MediaScanViewModel updates its scan-progress counters and scanned-album list in response to scan
// events, marshalled onto the UI thread via IDispatcher. With an ImmediateDispatcher those updates run
// inline, so publishing scan events on the bus moves the observable counters/collections synchronously.
public sealed class MediaScanViewModelTests
{
    private readonly SyncBus _bus = new();

    private MediaScanViewModel CreateViewModel()
    {
        return new MediaScanViewModel(
            Substitute.For<IMediaPoolService>(), _bus, new ImmediateDispatcher());
    }

    private static AlbumEntity Album(string name, string artist, string poolName, string root, string dir,
        int trackCount)
    {
        var album = new AlbumEntity(name, artist, 2000)
        {
            DirectoryPath = dir,
            MediaPool = new MediaPool { Id = MediaPoolId.Generate(), Name = poolName, RootPath = root }
        };
        for (var i = 0; i < trackCount; i++)
        {
            album.Tracks.Add(new TrackEntity($"{dir}/{i}.flac") { Name = $"T{i}", Index = i + 1 });
        }

        return album;
    }

    // ── File-scanned progress ────────────────────────────────────────────────────

    [Fact]
    public void FileScannedEvent_WithPath_IncrementsProcessed()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act — three files scanned.
        _bus.Publish(new MediaEngineFileScannedEvent("a.flac"));
        _bus.Publish(new MediaEngineFileScannedEvent("b.flac"));
        _bus.Publish(new MediaEngineFileScannedEvent("c.flac"));

        // Assert
        Assert.Equal(3, vm.Processed);
    }

    [Fact]
    public void FileScannedEvent_NullPath_IsTheCompletionSignal_NotProgress()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act — a null path marks scan completion (it must not count as a processed file).
        _bus.Publish(new MediaEngineFileScannedEvent(null));

        // Assert
        Assert.Equal(0, vm.Processed);
        Assert.False(vm.IsScanning);
    }

    // ── Album added ──────────────────────────────────────────────────────────────

    [Fact]
    public void AlbumAddedEvent_AddsScannedEntry_AndCountsIt()
    {
        // Arrange
        var vm = CreateViewModel();
        var album = Album("Rumours", "Fleetwood Mac", "Main", "/music", "/music/Fleetwood Mac/Rumours", 11);

        // Act
        _bus.Publish(new AlbumAddedEvent(album));

        // Assert
        Assert.Equal(1, vm.AlbumsFound);
        Assert.True(vm.HasScannedAlbums);
        var entry = Assert.Single(vm.ScannedAlbums);
        Assert.Equal("Rumours", entry.Name);
        Assert.Equal("Fleetwood Mac", entry.Artist);
        Assert.Equal(11, entry.TrackCount);
        Assert.Equal("Main", entry.PoolName);
        // Directory path is stored relative to the pool root.
        Assert.Equal(Path.Combine("Fleetwood Mac", "Rumours"), entry.RelativePath);
    }

    [Fact]
    public void AlbumAddedEvent_AlternatesRowStripingFlag()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act — two albums added in sequence.
        _bus.Publish(new AlbumAddedEvent(Album("A", "Artist", "P", "/m", "/m/Artist/A", 1)));
        _bus.Publish(new AlbumAddedEvent(Album("B", "Artist", "P", "/m", "/m/Artist/B", 1)));

        // Assert — striping alternates (first row not alternate, second is).
        Assert.Equal(2, vm.AlbumsFound);
        Assert.False(vm.ScannedAlbums[0].IsAlternate);
        Assert.True(vm.ScannedAlbums[1].IsAlternate);
    }
}
