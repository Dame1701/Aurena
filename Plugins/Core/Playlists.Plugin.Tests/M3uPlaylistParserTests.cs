// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Playlists.Plugin.Import;

namespace Playlists.Plugin.Tests;

// M3uPlaylistParser is the read counterpart to the export side's M3uPlaylistFormatter: it turns extended-M3U
// text into the entries the import service links. These tests pin the #EXTINF parse, the "Artist - Title"
// split, and the directive/blank-line skipping the parser promises.
public sealed class M3uPlaylistParserTests
{
    [Fact]
    public void Parse_reads_duration_title_and_path_from_extinf()
    {
        var entry = Assert.Single(M3uPlaylistParser.Parse("#EXTM3U\n#EXTINF:213,Karma Police\nkarma.flac\n"));

        Assert.Equal("karma.flac", entry.RawPath);
        Assert.Equal(213, entry.DurationSeconds);
        Assert.Equal("Karma Police", entry.Title);
        Assert.Equal(string.Empty, entry.Artist);
    }

    [Fact]
    public void Parse_splits_artist_and_title_on_padded_hyphen()
    {
        var entry = Assert.Single(M3uPlaylistParser.Parse("#EXTINF:213,Radiohead - Karma Police\nkarma.flac\n"));

        Assert.Equal("Radiohead", entry.Artist);
        Assert.Equal("Karma Police", entry.Title);
    }

    [Fact]
    public void Parse_does_not_split_a_hyphenated_title_without_surrounding_spaces()
    {
        var entry = Assert.Single(M3uPlaylistParser.Parse("#EXTINF:10,Jack-in-the-box\ntoy.mp3\n"));

        Assert.Equal(string.Empty, entry.Artist);
        Assert.Equal("Jack-in-the-box", entry.Title);
    }

    [Fact]
    public void Parse_preserves_relative_paths_verbatim()
    {
        var entry = Assert.Single(M3uPlaylistParser.Parse("#EXTINF:1,x\n../Music/Album/01 x.flac\n"));

        Assert.Equal("../Music/Album/01 x.flac", entry.RawPath);
    }

    [Fact]
    public void Parse_treats_a_bare_path_with_no_extinf_as_unknown_duration()
    {
        var entry = Assert.Single(M3uPlaylistParser.Parse("song.mp3\n"));

        Assert.Equal(-1, entry.DurationSeconds);
        Assert.Equal(string.Empty, entry.Title);
    }

    [Fact]
    public void Parse_skips_blank_lines_and_unknown_directives()
    {
        var entries = M3uPlaylistParser.Parse("#EXTM3U\n\n#PLAYLIST:My Mix\n\na.mp3\n\nb.mp3\n");

        Assert.Equal(2, entries.Length);
        Assert.Equal("a.mp3", entries[0].RawPath);
        Assert.Equal("b.mp3", entries[1].RawPath);
    }

    [Fact]
    public void Parse_does_not_carry_extinf_across_a_consumed_path()
    {
        // The first #EXTINF belongs to a.mp3; b.mp3 has none and must not inherit a's facts.
        var entries = M3uPlaylistParser.Parse("#EXTINF:99,A - one\na.mp3\nb.mp3\n");

        Assert.Equal("one", entries[0].Title);
        Assert.Equal(99, entries[0].DurationSeconds);
        Assert.Equal(-1, entries[1].DurationSeconds);
        Assert.Equal(string.Empty, entries[1].Title);
    }

    [Fact]
    public void Parse_reads_crlf_line_endings()
    {
        var entry = Assert.Single(M3uPlaylistParser.Parse("#EXTM3U\r\n#EXTINF:5,x\r\na.mp3\r\n"));

        Assert.Equal("a.mp3", entry.RawPath);
        Assert.Equal(5, entry.DurationSeconds);
    }
}