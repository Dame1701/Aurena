using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.FileManager.FileExplorer;
using Aurena.Testing;
using NSubstitute;

namespace Aurena.FileManager.Tests;

// FileExplorerViewModel marshals its folder/file list updates onto the UI thread via the injected
// IDispatcher. Driven with an ImmediateDispatcher (runs inline), LoadRootAsync completes synchronously,
// so its ObservableCollection + property updates are observable the moment it returns. Without the
// dispatcher seam these awaited UI-thread marshals would deadlock in a test (no message loop) — which
// is exactly why this view model was previously untestable.
public sealed class FileExplorerViewModelTests
{
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();

    private FileExplorerViewModel CreateViewModel()
    {
        return new FileExplorerViewModel(_mediaPool, new ImmediateDispatcher());
    }

    private static MediaPool Pool(string name, string root)
    {
        return new MediaPool { Id = MediaPoolId.Generate(), Name = name, RootPath = root };
    }

    [Fact]
    public async Task LoadRoot_ShowsOnePoolFolderPerMediaPool()
    {
        // Arrange
        _mediaPool.GetAllAsync().Returns([Pool("Music", "/music"), Pool("Retro", "/retro")]);
        var vm = CreateViewModel();

        // Act
        await vm.LoadRootAsync();

        // Assert — each media pool becomes a top-level folder, in the order returned.
        Assert.Equal(["Music", "Retro"], vm.CurrentFolders.Select(f => f.Name));
        Assert.True(vm.CurrentFolders.All(f => f.IsMediaPool));
        Assert.True(vm.HasFolders);
    }

    [Fact]
    public async Task LoadRoot_ResetsBreadcrumbToTheRootCrumb_AndIsAtRoot()
    {
        // Arrange
        _mediaPool.GetAllAsync().Returns([Pool("Music", "/music")]);
        var vm = CreateViewModel();

        // Act
        await vm.LoadRootAsync();

        // Assert
        var crumb = Assert.Single(vm.BreadcrumbPath);
        Assert.Equal("Media Pools", crumb.Label);
        Assert.Null(crumb.FullPath); // the root crumb carries no path
        Assert.True(vm.IsAtRoot);
        Assert.False(vm.HasFiles);
    }

    [Fact]
    public async Task LoadRoot_NoPools_LeavesNoFoldersAndHasFoldersFalse()
    {
        // Arrange
        _mediaPool.GetAllAsync().Returns([]);
        var vm = CreateViewModel();

        // Act
        await vm.LoadRootAsync();

        // Assert
        Assert.Empty(vm.CurrentFolders);
        Assert.False(vm.HasFolders);
        Assert.Single(vm.BreadcrumbPath); // still has the "Media Pools" root crumb
    }

    [Fact]
    public async Task LoadRoot_CalledAgain_ReplacesPreviousFolders()
    {
        // Arrange — first load shows two pools.
        _mediaPool.GetAllAsync().Returns([Pool("A", "/a"), Pool("B", "/b")]);
        var vm = CreateViewModel();
        await vm.LoadRootAsync();

        // Act — the pool set changes; a reload reflects only the new set (no duplicates).
        _mediaPool.GetAllAsync().Returns([Pool("C", "/c")]);
        await vm.LoadRootAsync();

        // Assert
        Assert.Equal(["C"], vm.CurrentFolders.Select(f => f.Name));
    }
}
