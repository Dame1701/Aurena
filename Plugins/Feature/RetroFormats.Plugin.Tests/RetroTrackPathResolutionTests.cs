// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Tests;

// A scanned retro track stores its FilePath RELATIVE to its media pool — RetroScanService sets MediaPoolId on
// every track it creates. Anything reading that path must resolve it, and the canonical resolver is
// IMediaPoolService.ResolvePath, whose one line is:
//
//     track is IFileTrack fileTrack ? Resolve(fileTrack.MediaPoolId, track.FilePath) : track.FilePath
//
// So a track that does not implement IFileTrack is silently passed through unresolved. RetroTrack did not,
// which is what would have made a retro export find zero files — the same bug that shipped for albums. These
// tests pin the dispatch condition and the pool id it carries; the resolution arithmetic itself belongs to
// MediaPool, exercised here through the real MediaPool.ToAbsolute rather than a stand-in.
public sealed class RetroTrackPathResolutionTests
{
    private const string PoolRoot = "/music/retro";
    private static readonly MediaPoolId PoolId = MediaPoolId.Generate();

    [Fact]
    public void AScannedRetroTrack_IsPoolBacked()
    {
        Assert.IsAssignableFrom<IFileTrack>(TrackAt("C64/Commando.sid"));
    }

    [Fact]
    public void APoolBackedTrack_ReportsThePoolItWasScannedInto()
    {
        var track = (IFileTrack)TrackAt("C64/Commando.sid");

        Assert.Equal(PoolId, track.MediaPoolId);
    }

    // A pool id of default is what Resolve treats as "no such pool", so it returns the path untouched rather
    // than combining it with some unrelated pool's root.
    [Fact]
    public void ATrackWithNoPool_ReportsNoPool()
    {
        var track = (IFileTrack)new RetroTrack("C64/Commando.sid")
        {
            MediaPoolId = null
        };

        Assert.Equal(default, track.MediaPoolId);
    }

    // The composition ResolvePath performs once it has dispatched, through the real MediaPool.
    [Fact]
    public void APoolRelativePath_ComposesOntoThePoolRoot()
    {
        var pool = new MediaPool
        {
            Id = PoolId,
            RootPath = PoolRoot
        };

        Assert.Equal(
            Path.Combine(PoolRoot, "C64", "Commando.sid"),
            pool.ToAbsolute(TrackAt("C64/Commando.sid").FilePath));
    }

    // A track already holding an absolute path (one outside any pool) must survive untouched.
    [Fact]
    public void AnAbsolutePath_IsLeftAlone()
    {
        var pool = new MediaPool
        {
            Id = PoolId,
            RootPath = PoolRoot
        };

        Assert.Equal(
            "/elsewhere/hvsc/Commando.sid",
            pool.ToAbsolute(TrackAt("/elsewhere/hvsc/Commando.sid").FilePath));
    }

    private static RetroTrack TrackAt(string filePath) => new(filePath)
    {
        MediaPoolId = PoolId
    };
}