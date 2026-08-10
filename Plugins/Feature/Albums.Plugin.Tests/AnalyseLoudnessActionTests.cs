// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.LoudnessAnalysis;
using Albums.Plugin.Tracks;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using AlbumTrack = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

// Step 5d + 7 (origin): the per-album "Analyse loudness" action builds a deep-analysis workflow for the
// album — the whole album as one group (so its album gain combines every track), resolving each file to an
// absolute path under its pool. Resume-aware: an album already fully deep-analysed is skipped.
public sealed class AnalyseLoudnessActionTests
{
    // Reproduces the pre-resume "measure everything" behaviour for the path/grouping assertions.
    private static bool AllNeedDeep(TrackId _) => true;

    private static AlbumEntity AlbumWith(params (string RelativePath, double Seconds)[] tracks)
    {
        var album = new AlbumEntity("An Album", "An Artist", 2000)
        {
            DirectoryPath = "An Artist/An Album"
        };
        foreach (var (path, seconds) in tracks)
        {
            album.Tracks.Add(new AlbumTrack(path)
            {
                Name = Path.GetFileNameWithoutExtension(path),
                Duration = TimeSpan.FromSeconds(seconds)
            });
        }

        return album;
    }

    [Fact]
    public void BuildParameters_makes_one_group_of_every_track_with_absolute_paths()
    {
        var album = AlbumWith(
            ("An Artist/An Album/01.flac", 200),
            ("An Artist/An Album/02.flac", 240));

        var parameters = AnalyseLoudnessAction.BuildParameters(album, "/music", AllNeedDeep);

        Assert.NotNull(parameters);
        var group = Assert.Single(parameters.Groups);
        Assert.Equal(AlbumFacetMapper.Source, group.SourceId);
        Assert.Equal(2, group.Tracks.Length);
        Assert.Equal("/music/An Artist/An Album/01.flac", group.Tracks[0].FilePath);
        Assert.Equal(TimeSpan.FromSeconds(200), group.Tracks[0].Duration);
        Assert.Equal("/music/An Artist/An Album/02.flac", group.Tracks[1].FilePath);
        // The track ids are carried from the album so the store keys line up with the badge.
        Assert.Equal(album.Tracks.Select(t => t.Id), group.Tracks.Select(t => t.TrackId));
    }

    [Fact]
    public void BuildParameters_returns_null_for_an_album_with_no_tracks()
    {
        Assert.Null(AnalyseLoudnessAction.BuildParameters(AlbumWith(), "/music", AllNeedDeep));
    }

    [Fact]
    public void BuildParameters_leaves_paths_as_is_when_there_is_no_pool_root()
    {
        var album = AlbumWith(("/abs/01.flac", 100));

        var parameters = AnalyseLoudnessAction.BuildParameters(album, poolRoot: null, AllNeedDeep);

        Assert.NotNull(parameters);
        Assert.Equal("/abs/01.flac", parameters.Groups[0].Tracks[0].FilePath);
    }

    [Fact]
    public void BuildParameters_returns_null_when_the_whole_album_is_already_deep_analysed()
    {
        var album = AlbumWith(
            ("An Artist/An Album/01.flac", 200),
            ("An Artist/An Album/02.flac", 240));

        // Nothing needs deep analysis — the album is skipped so a re-run resumes rather than restarts.
        Assert.Null(AnalyseLoudnessAction.BuildParameters(album, "/music", _ => false));
    }

    [Fact]
    public void BuildParameters_includes_the_whole_album_when_any_track_still_needs_analysis()
    {
        var album = AlbumWith(
            ("An Artist/An Album/01.flac", 200),
            ("An Artist/An Album/02.flac", 240));
        var firstTrackId = album.Tracks[0].Id;

        // Only one track needs it, but album gain needs every track — so the whole album is measured.
        var parameters = AnalyseLoudnessAction.BuildParameters(album, "/music", id => id == firstTrackId);

        Assert.NotNull(parameters);
        Assert.Equal(2, Assert.Single(parameters.Groups).Tracks.Length);
    }
}
