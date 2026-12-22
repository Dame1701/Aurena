// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Infrastructure.Data;
using Aurena.Testing;
using Microsoft.EntityFrameworkCore;

namespace Aurena.Tests.Infrastructure;

// A Windows install written before relative paths were always '/' holds '\' rows. A rescan computes the '/'
// form, so without this clean-up it would not recognise any existing track or album and would add them all again.
public sealed class StoredPathSeparatorMigrationTests
{
    private const string BeforeCleanUp = "20260825103112_AddMediaPoolLastScanned";

    [Fact]
    public async Task LegacyBackslashPaths_BecomeForwardSlashes_AndAbsolutePathsAreLeftAlone()
    {
        var (relative, absolute) = await StoredPathMigrationProbe.MigrateAsync(
            dbPath => new AurenaContext(new DbContextOptionsBuilder<AurenaContext>()
                .UseSqlite($"Data Source={dbPath};Pooling=False").Options),
            BeforeCleanUp, "Aud_PlayQueueEntry", "FilePath");

        Assert.Equal("Artist/Album/01.flac", relative);
        Assert.Equal(StoredPathMigrationProbe.Absolute, absolute);
    }
}
