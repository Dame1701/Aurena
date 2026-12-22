// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using RetroFormats.Plugin.Data.Repository;
using Aurena.Testing;
using Microsoft.EntityFrameworkCore;

namespace RetroFormats.Plugin.Tests;

// A Windows install written before relative paths were always '/' holds '\' rows. A rescan computes the '/'
// form, so without this clean-up it would not recognise any existing track or album and would add them all again.
public sealed class StoredPathSeparatorMigrationTests
{
    private const string BeforeCleanUp = "20260821131107_AddRetroTrackIsBeeper";

    [Theory]
    [InlineData("Ret_RetroTrack", "FilePath")]
    [InlineData("Ret_RetroCollection", "DirectoryPath")]
    public async Task LegacyBackslashPaths_BecomeForwardSlashes_AndAbsolutePathsAreLeftAlone(
        string table, string column)
    {
        var (relative, absolute) = await StoredPathMigrationProbe.MigrateAsync(
            dbPath => new RetroContext(new DbContextOptionsBuilder<RetroContext>()
                .UseSqlite($"Data Source={dbPath};Pooling=False").Options),
            BeforeCleanUp, table, column);

        Assert.Equal("Artist/Album/01.flac", relative);
        Assert.Equal(StoredPathMigrationProbe.Absolute, absolute);
    }
}
