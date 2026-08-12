// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using AudioTransformation.Plugin.Workflow;

namespace AudioTransformation.Plugin.Tests;

// The exact bytes of the .m3u8 an export writes — the interchange format other players read, so the shape
// (extended-M3U header, one #EXTINF + path pair per track, LF endings) is what matters.
public sealed class M3uPlaylistFormatterTests
{
    [Fact]
    public void Build_StartsWithTheExtendedM3uHeader()
    {
        var content = M3uPlaylistFormatter.Build([Entry("01 - Dreams.flac", 257, "Fleetwood Mac - Dreams")]);

        Assert.StartsWith("#EXTM3U\n", content);
    }

    [Fact]
    public void Build_WritesAnExtinfLineThenThePath_ForEachTrack()
    {
        var content = M3uPlaylistFormatter.Build(
        [
            Entry("01 - Dreams.flac", 257, "Fleetwood Mac - Dreams"),
            Entry("02 - The Chain.flac", 271, "Fleetwood Mac - The Chain")
        ]);

        Assert.Equal(
            new[]
            {
                "#EXTM3U",
                "#EXTINF:257,Fleetwood Mac - Dreams",
                "01 - Dreams.flac",
                "#EXTINF:271,Fleetwood Mac - The Chain",
                "02 - The Chain.flac"
            },
            content.TrimEnd('\n').Split('\n'));
    }

    // -1 is the M3U convention for "length not known"; a produced tune can reach here without a duration.
    [Fact]
    public void Build_WritesUnknownDurationAsMinusOne()
    {
        var content = M3uPlaylistFormatter.Build([Entry("01 - Tune.flac", 0, "Tune")]);

        Assert.Contains("#EXTINF:-1,Tune\n", content);
    }

    // A rogue newline in a title (it comes from a tag) would otherwise forge an extra playlist line.
    [Fact]
    public void Build_FlattensLineBreaksInTitlesAndPaths()
    {
        var content = M3uPlaylistFormatter.Build([Entry("a\nb.flac", 100, "Bad\r\nTitle")]);

        Assert.Contains("#EXTINF:100,Bad  Title\n", content);
        Assert.Contains("a b.flac\n", content);
    }

    [Fact]
    public void Build_OfNothing_IsJustTheHeader()
    {
        Assert.Equal("#EXTM3U\n", M3uPlaylistFormatter.Build([]));
    }

    private static PlaylistFileEntry Entry(string path, int seconds, string title) =>
        new(path, seconds, title);
}
