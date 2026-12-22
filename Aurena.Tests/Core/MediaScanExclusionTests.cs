// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;

namespace Aurena.Tests.Core;

// MediaScanExclusion is the "don't scan this folder" convention: a directory carrying the marker file is
// reported excluded, and EnsureMarker drops that file idempotently. These touch a real temp directory
// since the whole point is a file on disk.
public sealed class MediaScanExclusionTests : IDisposable
{
    private readonly string _dir;

    public MediaScanExclusionTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), $"aurena-noscan-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, true);
        }
    }

    [Fact]
    public void IsExcluded_IsFalse_ForAnUnmarkedDirectory()
    {
        Assert.False(MediaScanExclusion.IsExcluded(_dir));
    }

    [Fact]
    public void EnsureMarker_ThenIsExcluded_RoundTrips()
    {
        MediaScanExclusion.EnsureMarker(_dir);

        Assert.True(File.Exists(Path.Combine(_dir, MediaScanExclusion.MarkerFileName)));
        Assert.True(MediaScanExclusion.IsExcluded(_dir));
    }

    [Fact]
    public void EnsureMarker_IsIdempotent_AndPreservesExistingContent()
    {
        var path = Path.Combine(_dir, MediaScanExclusion.MarkerFileName);
        File.WriteAllText(path, "hand-written");

        // A second call must not overwrite a marker that is already there.
        MediaScanExclusion.EnsureMarker(_dir);

        Assert.Equal("hand-written", File.ReadAllText(path));
    }
}