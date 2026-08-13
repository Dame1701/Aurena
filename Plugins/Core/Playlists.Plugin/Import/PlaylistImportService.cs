// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Events;

namespace Playlists.Plugin.Import;

/// <summary>Outcome of an import: how many rows were linked and how many were dropped as missing.</summary>
// Public because it is returned by IPlaylistImportService, whose consumer is the public XAML-bound editor
// view-model ctor.
public readonly record struct PlaylistImportResult(string PlaylistName, int Imported, int Skipped);

/// <summary>
///     Imports an exported <c>.m3u8</c> as a linked "imported" playlist: it references the audio files in
///     place — no copy, no media pool — and stores only a database entry pointing at their absolute paths, so
///     deleting the playlist later leaves the files untouched (feature-gap report §1d). This is the
///     "link, don't ingest" model.
/// </summary>
// Public only because the public, XAML-bound PlaylistsEditorViewModel takes it as a ctor dependency (a
// language requirement, like the plugin's other public VM deps); the implementation stays internal.
public interface IPlaylistImportService
{
    Task<PlaylistImportResult> ImportAsync(string m3uPath);
}

internal sealed class PlaylistImportService(IMemoryMessageBus messageBus) : IPlaylistImportService
{
    public async Task<PlaylistImportResult> ImportAsync(string m3uPath)
    {
        var content = await File.ReadAllTextAsync(m3uPath);
        var entries = M3uPlaylistParser.Parse(content);

        // Resolve each entry's path against the .m3u8's OWN folder — an exported playlist writes its tracks
        // as file names beside itself, so it stays valid wherever the exported folder is copied to.
        var baseDirectory = Path.GetDirectoryName(Path.GetFullPath(m3uPath)) ?? string.Empty;

        var rows = ImmutableArray.CreateBuilder<PlaylistTrackSnapshot>();
        var skipped = 0;

        foreach (var entry in entries)
        {
            var absolutePath = ResolveAbsolute(baseDirectory, entry.RawPath);

            // A linked file that isn't there is dropped and counted, exactly as playback drops a track it
            // can't resolve — importing a stale playlist gives what still exists, not an error.
            if (absolutePath is null || !File.Exists(absolutePath))
            {
                skipped++;
                continue;
            }

            var displayName = string.IsNullOrWhiteSpace(entry.Title)
                ? Path.GetFileNameWithoutExtension(absolutePath)
                : entry.Title;
            var durationTicks = entry.DurationSeconds > 0
                ? TimeSpan.FromSeconds(entry.DurationSeconds).Ticks
                : 0;

            rows.Add(PlaylistTrackSnapshot.Linked(
                absolutePath, rows.Count, displayName, entry.Artist, durationTicks));
        }

        var name = Path.GetFileNameWithoutExtension(m3uPath);
        messageBus.Publish(new AddPlaylistEvent(new PlaylistWrite(
            PlaylistId.Generate(),
            name,
            Version: default,
            SmartRules: null,
            rows.ToImmutable(),
            ImportedFromPath: Path.GetFullPath(m3uPath))));

        return new PlaylistImportResult(name, rows.Count, skipped);
    }

    // Absolute paths in the file are honoured as-is; a relative path is resolved against the playlist's folder
    // and normalised (so "../Music/x.flac" collapses). A malformed path that can't be combined is treated as
    // missing rather than throwing the whole import.
    private static string? ResolveAbsolute(string baseDirectory, string rawPath)
    {
        try
        {
            return Path.IsPathRooted(rawPath)
                ? Path.GetFullPath(rawPath)
                : Path.GetFullPath(Path.Combine(baseDirectory, rawPath));
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }
}
