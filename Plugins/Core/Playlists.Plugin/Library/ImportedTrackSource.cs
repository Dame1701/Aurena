// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Data.Repository;

namespace Playlists.Plugin.Library;

/// <summary>
///     The track source for imported-playlist rows: it resolves a row back to a <see cref="LinkedTrack" />
///     carrying the absolute path stored on the row, exactly as the album/retro sources resolve their pool
///     tracks. Registering it as an <see cref="ITrackSource" /> is what makes an imported playlist playable
///     and exportable for free — both local playback (<c>AudioPlayService.EnsurePlayableAsync</c>) and the
///     export resolver drive path-less rows through this same seam. (Subsonic streaming resolves via
///     <c>ILibrarySource</c> instead, which imported tracks don't join, so they're desktop-only for now.)
///     <para>
///         A row that no longer resolves (its <c>LinkedFilePath</c> was cleared, or the id is unknown) is
///         simply omitted, mirroring how a missing library track drops out — a linked file that has since
///         moved or been deleted then fails to open at playback, as any track would.
///     </para>
/// </summary>
internal sealed class ImportedTrackSource(IServiceScopeFactory scopeFactory) : ITrackSource
{

    // SQLite caps host parameters (~999), so a many-id resolve queries in chunks rather than one IN list —
    // matching AlbumTrackSource.
    private const int ResolveChunkSize = 500;
    // A fixed, well-known id (like AlbumFacetMapper.Source) so imported rows persisted in one session resolve
    // in the next. Never reuse this GUID for another source.
    public static readonly SourceId Source = (SourceId)new Guid("b1f3d6c2-2e4a-4d7b-9c1e-5a0f8e3c7d42");

    public SourceId SourceId => Source;

    public async Task<ITrack?> ResolveAsync(string trackId)
    {
        var resolved = await ResolveManyAsync([trackId]);
        return resolved.Count > 0 ? resolved[0] : null;
    }

    public async Task<IReadOnlyList<ITrack>> ResolveManyAsync(IReadOnlyList<string> trackIds)
    {
        if (trackIds.Count == 0)
        {
            return [];
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<PlaylistContext>();

        var resolved = new List<ITrack>(trackIds.Count);
        foreach (var chunk in trackIds.Distinct().Chunk(ResolveChunkSize))
        {
            var rows = await context.Set<PlaylistTrack>().AsNoTracking()
                .Where(t => t.SourceId == Source && t.LinkedFilePath != null && chunk.Contains(t.TrackId))
                .Select(t => new
                {
                    t.TrackId,
                    t.Name,
                    t.ArtistName,
                    t.DurationTicks,
                    t.LinkedFilePath
                })
                .ToListAsync();

            foreach (var row in rows)
            {
                if (!TrackId.TryParse(row.TrackId, out var id))
                {
                    continue;
                }

                resolved.Add(new LinkedTrack(
                    id, row.Name, row.ArtistName, TimeSpan.FromTicks(row.DurationTicks), row.LinkedFilePath!));
            }
        }

        return resolved;
    }
}