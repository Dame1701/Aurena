// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Playlists.Plugin.Data.Models;

namespace Playlists.Plugin.Library;

/// <summary>
///     Resolves a playlist's rows back to their real, path-bearing tracks (an album's MP3, a retro tune's
///     .sid), in playlist order. A playlist row carries only denormalised display facts — its FilePath is
///     always empty (<see cref="PlaylistRowTrack" />), resolved lazily at playback — so exporting a playlist
///     first has to ask each row's owning source for the real track. This mirrors what
///     <c>AudioPlayService.EnsurePlayableAsync</c> does per track at preroll, but batched per source for a
///     whole playlist (an export is not real-time, but a playlist drawn from many albums should still cost one
///     round trip per source, not one per row).
///     <para>
///         A row whose source is absent (its plugin was removed) or that no longer resolves is dropped, exactly
///         as playback drops it — the export dialog counts the shortfall against the total (§12.6).
///     </para>
/// </summary>
internal interface IPlaylistTrackResolver
{
    Task<IReadOnlyList<ITrack>> ResolveAsync(IReadOnlyList<PlaylistTrackSnapshot> rows);
}

internal sealed class PlaylistTrackResolver(IEnumerable<ITrackSource> trackSources) : IPlaylistTrackResolver
{
    private readonly Dictionary<SourceId, ITrackSource> _trackSources =
        trackSources.ToDictionary(ts => ts.SourceId);

    public async Task<IReadOnlyList<ITrack>> ResolveAsync(IReadOnlyList<PlaylistTrackSnapshot> rows)
    {
        // One batched query per source, not one per row: a playlist drawn from several albums and a retro pack
        // still costs a round trip per source. Keyed by (source, id) because a track id is only promised
        // unique within its own source.
        var resolved = new Dictionary<(SourceId Source, string TrackId), ITrack>();

        foreach (var group in rows.GroupBy(r => r.SourceId))
        {
            // A source that isn't registered means its plugin was removed; its rows simply drop, exactly as
            // playback drops a track it can no longer resolve.
            if (!_trackSources.TryGetValue(group.Key, out var source))
            {
                continue;
            }

            var ids = group.Select(r => r.TrackId).Distinct().ToList();
            foreach (var track in await source.ResolveManyAsync(ids))
            {
                resolved[(group.Key, track.Id.ToString())] = track;
            }
        }

        // Reassemble in playlist order — the batched resolve returns tracks unordered — dropping any row that
        // did not resolve.
        return rows
            .OrderBy(r => r.Index)
            .Select(r => resolved.GetValueOrDefault((r.SourceId, r.TrackId)))
            .Where(track => track is not null)
            .Select(track => track!)
            .ToList();
    }
}