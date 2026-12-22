// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MessageBus;
using NSubstitute;
using Playlists.Plugin.Events;
using Playlists.Plugin.Import;
using Playlists.Plugin.Library;

namespace Playlists.Plugin.Tests;

// PlaylistImportService turns an exported .m3u8 into a linked "imported" playlist: it references the audio
// files where they sit (no copy, no media pool) and publishes an AddPlaylistEvent. These tests pin the
// relative-path resolution, the missing-file drop, and the imported markers a delete later relies on.
public sealed class PlaylistImportServiceTests : IDisposable
{
    private readonly IMemoryMessageBus _messageBus = Substitute.For<IMemoryMessageBus>();
    private readonly string _tempDir;

    public PlaylistImportServiceTests()
    {
        _tempDir = Directory.CreateTempSubdirectory("aurena-import-test").FullName;
    }

    public void Dispose() => Directory.Delete(_tempDir, true);

    private async Task<AddPlaylistEvent?> ImportAsync(string m3uRelativePath)
    {
        AddPlaylistEvent? captured = null;
        _messageBus.When(x => x.Publish(Arg.Any<AddPlaylistEvent>()))
            .Do(ci => captured = ci.Arg<AddPlaylistEvent>());

        await new PlaylistImportService(_messageBus).ImportAsync(Path.Combine(_tempDir, m3uRelativePath));

        return captured;
    }

    private void WriteFile(string relativePath, string content = "audio")
    {
        var full = Path.Combine(_tempDir, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    [Fact]
    public async Task Import_links_present_files_by_absolute_path_resolved_against_the_m3u_folder()
    {
        WriteFile("a.flac");
        WriteFile("sub/b.mp3");
        WriteFile("Mix.m3u8", "#EXTM3U\n#EXTINF:100,Alice - A\na.flac\n#EXTINF:200,B\nsub/b.mp3\n");

        var write = (await ImportAsync("Mix.m3u8"))!.Playlist;

        Assert.Equal("Mix", write.Name);
        Assert.Equal(2, write.Tracks.Length);

        var first = write.Tracks[0];
        Assert.Equal(Path.Combine(_tempDir, "a.flac"), first.LinkedFilePath);
        Assert.Equal(ImportedTrackSource.Source, first.SourceId);
        Assert.Equal("A", first.Name);
        Assert.Equal("Alice", first.ArtistName);
        Assert.Equal(TimeSpan.FromSeconds(100).Ticks, first.DurationTicks);

        Assert.Equal(Path.Combine(_tempDir, "sub", "b.mp3"), write.Tracks[1].LinkedFilePath);
    }

    [Fact]
    public async Task Import_marks_the_playlist_imported_with_the_source_m3u_path()
    {
        WriteFile("a.flac");
        WriteFile("Mix.m3u8", "a.flac\n");

        var write = (await ImportAsync("Mix.m3u8"))!.Playlist;

        Assert.Equal(Path.Combine(_tempDir, "Mix.m3u8"), write.ImportedFromPath);
    }

    [Fact]
    public async Task Import_drops_and_counts_files_that_do_not_exist()
    {
        WriteFile("here.flac");
        WriteFile("Mix.m3u8", "here.flac\ngone.flac\n");

        AddPlaylistEvent? captured = null;
        _messageBus.When(x => x.Publish(Arg.Any<AddPlaylistEvent>()))
            .Do(ci => captured = ci.Arg<AddPlaylistEvent>());

        var result = await new PlaylistImportService(_messageBus)
            .ImportAsync(Path.Combine(_tempDir, "Mix.m3u8"));

        Assert.Equal(1, result.Imported);
        Assert.Equal(1, result.Skipped);
        Assert.Single(captured!.Playlist.Tracks);
        Assert.Equal(Path.Combine(_tempDir, "here.flac"), captured.Playlist.Tracks[0].LinkedFilePath);
    }

    [Fact]
    public async Task Import_resolves_parent_relative_paths()
    {
        // The playlist sits in a subfolder and points up-and-over at a sibling file.
        WriteFile("Music/track.flac");
        WriteFile("Playlists/Mix.m3u8", "../Music/track.flac\n");

        var write = (await ImportAsync(Path.Combine("Playlists", "Mix.m3u8")))!.Playlist;

        Assert.Equal(Path.Combine(_tempDir, "Music", "track.flac"), write.Tracks[0].LinkedFilePath);
    }

    [Fact]
    public async Task Import_numbers_surviving_rows_contiguously_from_zero()
    {
        WriteFile("a.flac");
        WriteFile("c.flac");
        // b is missing between two present files — the survivors must still index 0,1 with no gap.
        WriteFile("Mix.m3u8", "a.flac\nb.flac\nc.flac\n");

        var write = (await ImportAsync("Mix.m3u8"))!.Playlist;

        Assert.Equal([0, 1], write.Tracks.Select(t => t.Index).ToArray());
    }
}