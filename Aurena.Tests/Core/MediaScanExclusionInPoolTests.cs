// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;

namespace Aurena.Tests.Core;

// The pool-relative exclusion check the artwork sweep and the deep-loudness pass share, so both skip a podcast download
// folder (or any marked folder) inside a media pool the same way the file scan does.
public sealed class MediaScanExclusionInPoolTests : IDisposable
{
    private readonly string _poolRoot = Path.Combine(Path.GetTempPath(), $"aurena-excl-{Guid.NewGuid():N}");

    public MediaScanExclusionInPoolTests()
    {
        Directory.CreateDirectory(_poolRoot);
    }

    public void Dispose()
    {
        if (Directory.Exists(_poolRoot))
        {
            Directory.Delete(_poolRoot, true);
        }
    }

    private string MakeDir(string relative)
    {
        var dir = Path.Combine(_poolRoot, relative);
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void AFolderCarryingTheMarker_IsExcluded()
    {
        MakeDir("Podcasts");
        File.WriteAllText(Path.Combine(_poolRoot, "Podcasts", MediaScanExclusion.MarkerFileName), "");

        Assert.True(MediaScanExclusion.IsExcluded(_poolRoot, "Podcasts"));
    }

    [Fact]
    public void AnOrdinaryAlbumFolder_IsNotExcluded()
    {
        MakeDir("Pink Floyd/DSOTM");

        Assert.False(MediaScanExclusion.IsExcluded(_poolRoot, "Pink Floyd/DSOTM"));
    }

    [Fact]
    public void AnAlbumAtThePoolRoot_IsJudgedAgainstThePoolRootMarker()
    {
        // An empty relative path means the album lives at the pool root, so the pool root's own marker decides.
        File.WriteAllText(Path.Combine(_poolRoot, MediaScanExclusion.MarkerFileName), "");

        Assert.True(MediaScanExclusion.IsExcluded(_poolRoot, string.Empty));
    }
}