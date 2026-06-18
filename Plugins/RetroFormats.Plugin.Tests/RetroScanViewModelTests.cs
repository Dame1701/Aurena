using Aurena.Testing;
using Aurena.UI.Common;
using RetroFormats.Plugin.Library;

namespace RetroFormats.Plugin.Tests;

// RetroScanViewModel tracks retro-scan progress by reacting to scan events, marshalled onto the UI
// thread via IDispatcher. With an ImmediateDispatcher those updates run inline, so publishing scan
// events on the bus moves the observable counters synchronously.
public sealed class RetroScanViewModelTests
{
    private readonly SyncBus _bus = new();

    private RetroScanViewModel CreateViewModel()
    {
        return new RetroScanViewModel(_bus, new ImmediateDispatcher());
    }

    [Fact]
    public void ScanStartedEvent_SetsTotalAndResetsCounters()
    {
        // Arrange — a view model that has already counted some progress.
        var vm = CreateViewModel();
        _bus.Publish(new RetroFileScannedEvent());
        _bus.Publish(new RetroCollectionFoundEvent("Old", "Pool", "old/path"));

        // Act — a new scan announces its total and resets the counters and found-list.
        _bus.Publish(new RetroScanStartedEvent(42));

        // Assert
        Assert.Equal(42, vm.Total);
        Assert.Equal(0, vm.Processed);
        Assert.Equal(0, vm.CollectionsFound);
        Assert.Empty(vm.ScannedCollections);
    }

    [Fact]
    public void FileScannedEvent_IncrementsProcessed()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act
        _bus.Publish(new RetroFileScannedEvent());
        _bus.Publish(new RetroFileScannedEvent());

        // Assert
        Assert.Equal(2, vm.Processed);
    }

    [Fact]
    public void CollectionFoundEvent_AddsNewEntry_AndCountsIt()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act
        _bus.Publish(new RetroCollectionFoundEvent("Turrican", "Amiga", "Games/Turrican"));

        // Assert
        Assert.Equal(1, vm.CollectionsFound);
        Assert.True(vm.HasScannedCollections);
        var entry = Assert.Single(vm.ScannedCollections);
        Assert.Equal("Turrican", entry.Name);
        Assert.Equal("Amiga", entry.PoolName);
        Assert.Equal("Games/Turrican", entry.RelativePath);
        Assert.Equal(MediaScanItemStatus.Added, entry.Status);
    }

    [Fact]
    public void CollectionUpdatedEvent_AddsUpdatedEntry()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act
        _bus.Publish(new RetroCollectionUpdatedEvent("Turrican", "Amiga", "Games/Turrican"));

        // Assert
        Assert.Equal(1, vm.CollectionsFound);
        var entry = Assert.Single(vm.ScannedCollections);
        Assert.Equal(MediaScanItemStatus.Updated, entry.Status);
    }

    [Fact]
    public void FoundEntries_AlternateRowStriping()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act — two collections turn up in sequence.
        _bus.Publish(new RetroCollectionFoundEvent("A", "P", "a"));
        _bus.Publish(new RetroCollectionUpdatedEvent("B", "P", "b"));

        // Assert — striping alternates regardless of New/Updated mix.
        Assert.Equal(2, vm.CollectionsFound);
        Assert.False(vm.ScannedCollections[0].IsAlternate);
        Assert.True(vm.ScannedCollections[1].IsAlternate);
    }

    [Fact]
    public void ScanCompletedEvent_DrivesIsScanningFlag()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act / Assert — the completion event carries the new scanning state.
        _bus.Publish(new RetroLibraryScanCompletedEvent(true));
        Assert.True(vm.IsScanning);

        _bus.Publish(new RetroLibraryScanCompletedEvent(false));
        Assert.False(vm.IsScanning);
    }
}
