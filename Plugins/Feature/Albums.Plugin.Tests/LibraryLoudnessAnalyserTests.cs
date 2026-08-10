// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.LoudnessAnalysis;
using Aurena.Core.TypedIds;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using AlbumTrack = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

// Step 5e + 7 (origin): the library sweep enumerates every album that still needs analysis into one workflow
// — one group per album, each resolved under its own pool; empties and fully deep-analysed albums skipped.
public sealed class LibraryLoudnessAnalyserTests
{
    // Reproduces the pre-resume "measure everything" behaviour for the grouping assertions.
    private static bool AllNeedDeep(TrackId _) => true;

    private static AlbumEntity Album(MediaPoolId pool, params string[] relativePaths)
    {
        var album = new AlbumEntity("An Album", "An Artist", 2000)
        {
            MediaPoolId = pool
        };
        foreach (var path in relativePaths)
        {
            album.Tracks.Add(new AlbumTrack(path)
            {
                Duration = TimeSpan.FromMinutes(3)
            });
        }

        return album;
    }

    [Fact]
    public void BuildParameters_makes_one_group_per_album_resolved_under_its_own_pool()
    {
        var poolA = MediaPoolId.Generate();
        var poolB = MediaPoolId.Generate();
        var roots = new Dictionary<MediaPoolId, string>
        {
            [poolA] = "/musicA",
            [poolB] = "/musicB"
        };
        var albums = new List<AlbumEntity>
        {
            Album(poolA, "Artist/One/01.flac"),
            Album(poolB, "Artist/Two/01.flac", "Artist/Two/02.flac")
        };

        var parameters = LibraryLoudnessAnalyser.BuildParameters(albums, roots, AllNeedDeep);

        Assert.NotNull(parameters);
        Assert.Equal(2, parameters.Groups.Length);
        Assert.Equal("/musicA/Artist/One/01.flac", parameters.Groups[0].Tracks[0].FilePath);
        Assert.Equal(2, parameters.Groups[1].Tracks.Length);
        Assert.Equal("/musicB/Artist/Two/02.flac", parameters.Groups[1].Tracks[1].FilePath);
    }

    [Fact]
    public void BuildParameters_skips_albums_with_no_tracks()
    {
        var pool = MediaPoolId.Generate();
        var roots = new Dictionary<MediaPoolId, string>
        {
            [pool] = "/music"
        };
        var albums = new List<AlbumEntity>
        {
            Album(pool), // empty → skipped
            Album(pool, "Artist/Two/01.flac")
        };

        var parameters = LibraryLoudnessAnalyser.BuildParameters(albums, roots, AllNeedDeep);

        Assert.NotNull(parameters);
        Assert.Single(parameters.Groups);
    }

    [Fact]
    public void BuildParameters_is_null_when_there_is_nothing_to_analyse()
    {
        Assert.Null(LibraryLoudnessAnalyser.BuildParameters([], new Dictionary<MediaPoolId, string>(), AllNeedDeep));
    }

    [Fact]
    public void BuildParameters_skips_albums_already_fully_deep_analysed()
    {
        var pool = MediaPoolId.Generate();
        var roots = new Dictionary<MediaPoolId, string>
        {
            [pool] = "/music"
        };
        var done = Album(pool, "Artist/Done/01.flac");
        var pending = Album(pool, "Artist/Pending/01.flac");

        // Only the pending album's track needs deep analysis; the done album drops out of the sweep.
        var pendingTrackId = pending.Tracks[0].Id;
        var parameters = LibraryLoudnessAnalyser.BuildParameters(
            [done, pending], roots, id => id == pendingTrackId);

        Assert.NotNull(parameters);
        var group = Assert.Single(parameters.Groups);
        Assert.Equal("/music/Artist/Pending/01.flac", group.Tracks[0].FilePath);
    }
}