using Albums.Plugin.Artwork;

namespace Albums.Plugin.Tests;

public class RefCountedLruCacheTests
{
    [Fact]
    public void RemoveUnreferenced_AfterAcquireAndReleaseOfUnheldEntry_RemovesIt()
    {
        // Arrange
        var cache = new RefCountedLruCache<string, object>(capacity: 10);
        cache.Add(TestData.KeyA, TestData.ValueA, references: 0);
        cache.TryAcquire(TestData.KeyA, out _);
        cache.Release(TestData.KeyA);

        // Act
        var removed = cache.RemoveUnreferenced();

        // Assert
        var only = Assert.Single(removed);
        Assert.Same(TestData.ValueA, only);
        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public void RemoveUnreferenced_WhileEntryIsHeld_KeepsIt()
    {
        // Arrange
        var cache = new RefCountedLruCache<string, object>(capacity: 10);
        cache.Add(TestData.KeyA, TestData.ValueA, references: 1);

        // Act
        var removed = cache.RemoveUnreferenced();

        // Assert
        Assert.Empty(removed);
        Assert.Equal(1, cache.Count);
    }

    [Fact]
    public void Add_OverCapacity_EvictsLeastRecentlyUsedUnheldEntry()
    {
        // Arrange
        var cache = new RefCountedLruCache<string, object>(capacity: 2);
        cache.Add(TestData.KeyA, TestData.ValueA, references: 0);
        cache.Add(TestData.KeyB, TestData.ValueB, references: 0);
        cache.TryAcquire(TestData.KeyA, out _);
        cache.Release(TestData.KeyA);

        // Act
        var evicted = cache.Add(TestData.KeyC, TestData.ValueC, references: 0);

        // Assert
        var only = Assert.Single(evicted);
        Assert.Same(TestData.ValueB, only);
    }

    [Fact]
    public void Add_OverCapacityWithEverythingHeld_EvictsNothing()
    {
        // Arrange
        var cache = new RefCountedLruCache<string, object>(capacity: 1);
        cache.Add(TestData.KeyA, TestData.ValueA, references: 1);

        // Act
        var evicted = cache.Add(TestData.KeyB, TestData.ValueB, references: 1);

        // Assert
        Assert.Empty(evicted);
        Assert.Equal(2, cache.Count);
    }

    [Fact]
    public void Replace_WhenOldValueIsHeld_DoesNotHandItBackForDisposal()
    {
        // Arrange
        var cache = new RefCountedLruCache<string, object>(capacity: 10);
        cache.Add(TestData.KeyA, TestData.ValueA, references: 1);

        // Act
        var toDispose = cache.Replace(TestData.KeyA, TestData.ValueB);

        // Assert
        Assert.Empty(toDispose);
    }

    [Fact]
    public void Replace_WhenOldValueIsHeld_NewEntryStaysPinnedUntilTheHolderReleases()
    {
        // Arrange
        var cache = new RefCountedLruCache<string, object>(capacity: 10);
        cache.Add(TestData.KeyA, TestData.ValueA, references: 1);
        cache.Replace(TestData.KeyA, TestData.ValueB);

        // Act
        var removedWhileHeld = cache.RemoveUnreferenced();
        cache.Release(TestData.KeyA);
        var removedAfterRelease = cache.RemoveUnreferenced();

        // Assert
        Assert.Empty(removedWhileHeld);
        var only = Assert.Single(removedAfterRelease);
        Assert.Same(TestData.ValueB, only);
    }

    [Fact]
    public void Replace_WhenOldValueIsUnheld_HandsItBackForDisposal()
    {
        // Arrange
        var cache = new RefCountedLruCache<string, object>(capacity: 10);
        cache.Add(TestData.KeyA, TestData.ValueA, references: 0);

        // Act
        var toDispose = cache.Replace(TestData.KeyA, TestData.ValueB);

        // Assert
        var only = Assert.Single(toDispose);
        Assert.Same(TestData.ValueA, only);
    }

    [Fact]
    public void Release_WithNoHolders_DoesNotGoNegative()
    {
        // Arrange
        var cache = new RefCountedLruCache<string, object>(capacity: 10);
        cache.Add(TestData.KeyA, TestData.ValueA, references: 0);
        cache.Release(TestData.KeyA);

        // Act
        cache.TryAcquire(TestData.KeyA, out _);
        var removedWhileHeld = cache.RemoveUnreferenced();

        // Assert
        Assert.Empty(removedWhileHeld);
    }

    private static class TestData
    {
        public const string KeyA = "a";
        public const string KeyB = "b";
        public const string KeyC = "c";

        public static readonly object ValueA = new();
        public static readonly object ValueB = new();
        public static readonly object ValueC = new();
    }
}
