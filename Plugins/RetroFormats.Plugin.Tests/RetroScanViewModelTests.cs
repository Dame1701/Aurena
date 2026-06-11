using Audora.Testing;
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
        _bus.Publish(new RetroCollectionFoundEvent());

        // Act — a new scan announces its total and resets the counters.
        _bus.Publish(new RetroScanStartedEvent(42));

        // Assert
        Assert.Equal(42, vm.Total);
        Assert.Equal(0, vm.Processed);
        Assert.Equal(0, vm.CollectionsFound);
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
    public void CollectionFoundEvent_IncrementsCollectionsFound()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act
        _bus.Publish(new RetroCollectionFoundEvent());

        // Assert
        Assert.Equal(1, vm.CollectionsFound);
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
