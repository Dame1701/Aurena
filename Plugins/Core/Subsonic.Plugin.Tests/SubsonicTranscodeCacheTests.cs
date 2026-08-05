// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Subsonic.Plugin;

namespace Subsonic.Plugin.Tests;

// SubsonicTranscodeCache stores completed transcodes so a repeat play is served as a seekable file rather
// than re-encoded. These pin what the stream endpoint relies on: a key that identifies the exact bytes (and
// invalidates when the source changes), a commit/lookup round-trip, and size-capped least-recently-used
// eviction where a cache hit counts as a use.
public sealed class SubsonicTranscodeCacheTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), $"aurena-transcode-cache-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    // ── Key identity ────────────────────────────────────────────────────────────────

    [Fact]
    public void KeyFor_IsStableForTheSameInputs_ButDiffersByTrackProfileAndCap()
    {
        var cache = new SubsonicTranscodeCache(_root, 1_000_000);
        var source = WriteSource("src.flac", "audio");
        var profile = Guid.NewGuid();

        var key = cache.KeyFor("tr-1", profile, 128, source);

        Assert.Equal(key, cache.KeyFor("tr-1", profile, 128, source));
        Assert.NotEqual(key, cache.KeyFor("tr-2", profile, 128, source));
        Assert.NotEqual(key, cache.KeyFor("tr-1", Guid.NewGuid(), 128, source));
        Assert.NotEqual(key, cache.KeyFor("tr-1", profile, 96, source));
    }

    [Fact]
    public void KeyFor_ChangesWhenTheSourceFileChanges()
    {
        var cache = new SubsonicTranscodeCache(_root, 1_000_000);
        var source = WriteSource("src.flac", "one");
        var profile = Guid.NewGuid();
        var before = cache.KeyFor("tr-1", profile, 0, source);

        File.WriteAllText(source, "one but replaced and longer");
        File.SetLastWriteTimeUtc(source, DateTime.UtcNow.AddMinutes(1));

        Assert.NotEqual(before, cache.KeyFor("tr-1", profile, 0, source));
    }

    // ── Commit / lookup ─────────────────────────────────────────────────────────────

    [Fact]
    public void Commit_ThenTryGetComplete_ReturnsTheStoredBytes_AndConsumesTheTemp()
    {
        var cache = new SubsonicTranscodeCache(_root, 1_000_000);
        Commit(cache, "key1", 4, out var tempPath);

        var path = cache.TryGetComplete("key1");

        Assert.NotNull(path);
        Assert.Equal(4, new FileInfo(path!).Length);
        Assert.False(File.Exists(tempPath));
        Assert.Null(cache.TryGetComplete("absent"));
    }

    // ── Eviction ────────────────────────────────────────────────────────────────────

    [Fact]
    public void Commit_EvictsLeastRecentlyUsed_UntilUnderCap()
    {
        var cache = new SubsonicTranscodeCache(_root, maxBytes: 450);
        Commit(cache, "A", 200, out _);
        Commit(cache, "B", 200, out _);
        Touch("A", minutesAgo: 10);
        Touch("B", minutesAgo: 5);

        // Total would be 600 > 450, so the oldest-accessed entry (A) is evicted back under the cap.
        Commit(cache, "C", 200, out _);

        Assert.Null(cache.TryGetComplete("A"));
        Assert.NotNull(cache.TryGetComplete("B"));
        Assert.NotNull(cache.TryGetComplete("C"));
    }

    [Fact]
    public void TryGetComplete_CountsAsAUse_SoAHitSurvivesEviction()
    {
        var cache = new SubsonicTranscodeCache(_root, maxBytes: 450);
        Commit(cache, "A", 200, out _);
        Commit(cache, "B", 200, out _);
        Touch("A", minutesAgo: 10);
        Touch("B", minutesAgo: 5);

        // A hit on the older entry bumps it to now — B is now the least recently used.
        Assert.NotNull(cache.TryGetComplete("A"));
        Commit(cache, "C", 200, out _);

        Assert.NotNull(cache.TryGetComplete("A"));
        Assert.Null(cache.TryGetComplete("B"));
    }

    // ── Helpers ─────────────────────────────────────────────────────────────────────

    private string WriteSource(string name, string content)
    {
        Directory.CreateDirectory(_root);
        var path = Path.Combine(_root, name);
        File.WriteAllText(path, content);
        return path;
    }

    private static void Commit(SubsonicTranscodeCache cache, string key, int bytes, out string tempPath)
    {
        var temp = cache.CreateTemp(out tempPath);
        Assert.NotNull(temp);
        temp!.Write(new byte[bytes]);
        temp.Dispose();
        cache.Commit(tempPath, key);
    }

    private void Touch(string key, int minutesAgo)
        => File.SetLastAccessTimeUtc(Path.Combine(_root, key), DateTime.UtcNow.AddMinutes(-minutesAgo));
}
