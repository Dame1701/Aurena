// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Search;
using Albums.Plugin.Tools.MergeAlbum;
using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using Aurena.UI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Albums.Plugin.Tests;

public sealed class AlbumPickerViewModelTests
{
    private readonly IAlbumStoreDouble _repo = Substitute.For<IAlbumStoreDouble>();
    private readonly IAlbumSearch _search = Substitute.For<IAlbumSearch>();

    [Fact]
    public async Task Open_ListsTheLibraryExceptTheExcludedAlbum()
    {
        // Arrange
        _repo.GetAllAlbumSummariesAsyncEnumerable(AlbumSortMode.Album, false)
            .Returns(Stream(TestData.Excluded, TestData.Beta, TestData.Alpha));

        // Act
        using var picker = NewPicker();
        await WaitUntilAsync(() => !picker.IsLoading);

        // Assert
        Assert.Equal([TestData.Beta.Id, TestData.Alpha.Id], picker.Results.Select(r => r.Item.Id));
    }

    [Fact]
    public async Task Search_WhenAnEarlierSearchFinishesLast_KeepsTheNewerResults()
    {
        // Arrange
        _repo.GetAllAlbumSummariesAsyncEnumerable(AlbumSortMode.Album, false).Returns(Stream());
        var slowAlbumsLoaded = new TaskCompletionSource<List<Album>>();
        var slowSearchStarted = false;
        _search.SearchAlbums("slow").Returns([TestData.Alpha.Id]);
        _search.SearchAlbums("fast").Returns([TestData.Beta.Id]);
        _repo.GetAlbumsByIdsWithTracksAsync(Arg.Is<IReadOnlyCollection<AlbumId>>(ids => ids.Contains(TestData.Alpha.Id)))
            .Returns(_ =>
            {
                slowSearchStarted = true;
                return slowAlbumsLoaded.Task;
            });
        _repo.GetAlbumsByIdsWithTracksAsync(Arg.Is<IReadOnlyCollection<AlbumId>>(ids => ids.Contains(TestData.Beta.Id)))
            .Returns([TestData.Beta]);
        using var picker = NewPicker();
        await WaitUntilAsync(() => !picker.IsLoading);

        // Act
        picker.SearchText = "slow";
        await WaitUntilAsync(() => slowSearchStarted);
        picker.SearchText = "fast";
        await WaitUntilAsync(() => picker.Results.Any(r => r.Item.Id == TestData.Beta.Id));
        slowAlbumsLoaded.SetResult([TestData.Alpha]);
        await Task.Delay(100);

        // Assert
        Assert.Equal([TestData.Beta.Id], picker.Results.Select(r => r.Item.Id));
    }

    [Fact]
    public async Task Search_WhenASearchThrows_ShowsNothingAndStillAnswersTheNextSearch()
    {
        // Arrange
        _repo.GetAllAlbumSummariesAsyncEnumerable(AlbumSortMode.Album, false).Returns(Stream());
        _search.SearchAlbums("boom").Returns(_ => throw new InvalidOperationException("index unavailable"));
        _search.SearchAlbums("fine").Returns([TestData.Alpha.Id]);
        _repo.GetAlbumsByIdsWithTracksAsync(Arg.Any<IReadOnlyCollection<AlbumId>>()).Returns([TestData.Alpha]);
        using var picker = NewPicker();
        await WaitUntilAsync(() => !picker.IsLoading);

        // Act
        picker.SearchText = "boom";
        await WaitUntilAsync(() => _search.ReceivedCalls().Any(c => Equals("boom", c.GetArguments()[0])));
        await WaitUntilAsync(() => !picker.IsLoading);
        var resultsAfterFailure = picker.Results.Count;
        picker.SearchText = "fine";
        await WaitUntilAsync(() => picker.Results.Count == 1);

        // Assert
        Assert.Equal(0, resultsAfterFailure);
        Assert.Equal(TestData.Alpha.Id, Assert.Single(picker.Results).Item.Id);
    }

    [Fact]
    public void DisabledTooltip_NamesTheLimitThePickerWasGiven()
    {
        // Arrange
        using var picker = NewPicker();
        for (var i = 0; i < TestData.Limit; i++)
        {
            picker.Select(Item(picker));
        }

        // Act
        var blocked = Item(picker);

        // Assert
        Assert.True(blocked.IsDisabled);
        Assert.Equal("Maximum of 5 albums reached", blocked.DisabledTooltip);
    }

    private AlbumPickerViewModel NewPicker()
    {
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(IAlbumReader)).Returns(_repo);
        provider.GetService(typeof(IAlbumWriter)).Returns(_repo);
        var scope = Substitute.For<IServiceScope>();
        scope.ServiceProvider.Returns(provider);
        var scopeFactory = Substitute.For<IServiceScopeFactory>();
        scopeFactory.CreateScope().Returns(scope);

        return new AlbumPickerViewModel(
            Substitute.For<IAlbumArtworkCacheService>(), _search, scopeFactory,
            TestData.Excluded.Id, TestData.Limit, NullLogger.Instance, new ImmediateDispatcher());
    }

    private static AlbumPickerItemViewModel Item(AlbumPickerViewModel picker)
    {
        var id = AlbumId.Generate();
        return new AlbumPickerItemViewModel(
            new AlbumPickerItem(id, "Name", "Artist", 2000,
                new AlbumIdAndService(Substitute.For<IAlbumArtworkCacheService>(), id)),
            picker);
    }

    private static async IAsyncEnumerable<Album> Stream(params Album[] albums)
    {
        foreach (var album in albums)
        {
            yield return album;
        }

        await Task.CompletedTask;
    }

    // Waits for something that should happen, so a passing run returns as soon as it does. The budget is long
    // because the debounce timer and these polls both need a thread-pool thread, and this assembly's
    // synchronous GStreamer tests can hold every one of them for seconds on a small runner.
    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        Assert.True(condition(), "Timed out waiting for the picker");
    }

    private static class TestData
    {
        public const int Limit = 5;

        public static readonly Album Excluded = new("Excluded", "Artist", 2000);
        public static readonly Album Alpha = new("Alpha", "Artist", 2001);
        public static readonly Album Beta = new("Beta", "Artist", 2002);
    }
}
