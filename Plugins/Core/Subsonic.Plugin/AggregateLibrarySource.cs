// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;

namespace Subsonic.Plugin;

// Presents the loaded ILibrarySource plugins (album, retro, …) to the Subsonic endpoints as one library.
// Ids are globally unique GUIDs (the tr-/al-/ar- prefix is entity type, not owning plugin), so a single-item
// lookup just asks each source in turn and takes the first non-null answer; a paged list is the sources laid
// end to end (each paged natively in its own order), sliced to the requested window.
//
// The common case is a single source (only the album plugin loaded): every call then delegates straight
// through, so nothing about today's paging changes. The multi-source path only runs when a second library
// (retro) is actually present.
internal sealed class AggregateLibrarySource : ILibrarySource
{
    private readonly IReadOnlyList<FolderEntry> _folders;
    private readonly IReadOnlyList<ILibrarySource> _sources;

    public AggregateLibrarySource(IReadOnlyList<ILibrarySource> sources)
    {
        _sources = sources;

        // One music folder per source, with a stable id derived from the source's SourceId so a client's
        // cached musicFolderId survives which other plugins happen to be loaded. Lets a client browse or
        // page a single library natively; absent a folder, the endpoints fall back to the merged view.
        _folders = sources
            .Select(s => new FolderEntry(FolderIdFor(s.SourceId), s.DisplayName, s))
            .ToList();
    }

    // The music folders a consumer can present as distinct libraries (id + label), one per source.
    public IReadOnlyList<(int Id, string Name)> Folders
        => _folders.Select(f => (f.Id, f.Name)).ToList();

    // The aggregate spans sources, so it isn't itself a browsable folder; the value is only present because
    // ILibrarySource requires it (each real source names its own folder).
    public string DisplayName => "Library";

    // An aggregate spans sources, so it has no single SourceId. It stays meaningful when exactly one source
    // is present; otherwise callers must resolve per track via FindOwningSourceAsync (setRating does), and
    // this throw is defensive — no endpoint reads it in the multi-source case.
    public SourceId SourceId => _sources.Count == 1
        ? _sources[0].SourceId
        : throw new NotSupportedException(
            "AggregateLibrarySource spans multiple sources; resolve per-track via FindOwningSourceAsync.");

    public Task<IReadOnlyList<LibraryAlbum>> GetAlbumListAsync(
        AlbumSortMode sort, bool descending, int size, int offset, int? fromYear = null, int? toYear = null)
        => SegmentPageAsync(size, offset,
            (s, sz, off) => s.GetAlbumListAsync(sort, descending, sz, off, fromYear, toYear));

    public Task<IReadOnlyList<LibraryAlbum>> GetAlbumsByGenreAsync(string genre, int size, int offset)
        => SegmentPageAsync(size, offset, (s, sz, off) => s.GetAlbumsByGenreAsync(genre, sz, off));

    public async Task<IReadOnlyList<LibraryAlbum>> GetRandomAlbumsAsync(int size)
    {
        if (size <= 0)
        {
            return [];
        }

        if (_sources.Count == 1)
        {
            return await _sources[0].GetRandomAlbumsAsync(size);
        }

        // Sample from every source, then re-sample the union so the result stays a random size-capped mix
        // rather than size-per-source.
        var pooled = new List<LibraryAlbum>();
        foreach (var source in _sources)
        {
            pooled.AddRange(await source.GetRandomAlbumsAsync(size));
        }

        return pooled.OrderBy(_ => Guid.NewGuid()).Take(size).ToList();
    }

    public Task<(LibraryAlbum Album, IReadOnlyList<LibrarySong> Songs)?> GetAlbumAsync(string albumId)
        => FirstAsync(s => s.GetAlbumAsync(albumId));

    public Task<IReadOnlyList<LibrarySong>> SearchSongsAsync(string query, int count, int offset)
        => SegmentPageAsync(count, offset, (s, c, off) => s.SearchSongsAsync(query, c, off));

    public Task<IReadOnlyList<LibraryAlbum>> SearchAlbumsAsync(string query, int count, int offset)
        => SegmentPageAsync(count, offset, (s, c, off) => s.SearchAlbumsAsync(query, c, off));

    public Task<IReadOnlyList<LibraryArtist>> SearchArtistsAsync(string query, int count, int offset)
        => SegmentPageAsync(count, offset, (s, c, off) => s.SearchArtistsAsync(query, c, off));

    public async Task<LibrarySong?> GetSongAsync(string songId)
    {
        foreach (var source in _sources)
        {
            if (await source.GetSongAsync(songId) is { } song)
            {
                return song;
            }
        }

        return null;
    }

    public async Task<IReadOnlyList<LibraryArtist>> GetArtistsAsync()
    {
        if (_sources.Count == 1)
        {
            return await _sources[0].GetArtistsAsync();
        }

        var artists = new List<LibraryArtist>();
        foreach (var source in _sources)
        {
            artists.AddRange(await source.GetArtistsAsync());
        }

        // Full set (no paging) so a global name sort is cheap. Same-named artists from different sources
        // stay distinct entries (different ids) — Aurena has no cross-plugin artist identity.
        return artists.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public Task<(LibraryArtist Artist, IReadOnlyList<LibraryAlbum> Albums)?> GetArtistAsync(string artistId)
        => FirstAsync(s => s.GetArtistAsync(artistId));

    public async Task<IReadOnlyList<LibraryGenre>> GetGenresAsync()
    {
        if (_sources.Count == 1)
        {
            return await _sources[0].GetGenresAsync();
        }

        var genres = new List<LibraryGenre>();
        foreach (var source in _sources)
        {
            genres.AddRange(await source.GetGenresAsync());
        }

        // A genre name shared across sources (unlikely, but "Pop" could appear in both) collapses to one row
        // with the counts summed.
        return genres
            .GroupBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
            .Select(grp => new LibraryGenre(
                grp.First().Name, grp.Sum(g => g.SongCount), grp.Sum(g => g.AlbumCount)))
            .OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public Task<IReadOnlyList<LibrarySong>> GetSongsByGenreAsync(string genre, int count, int offset)
        => SegmentPageAsync(count, offset, (s, c, off) => s.GetSongsByGenreAsync(genre, c, off));

    public async Task<string?> GetCoverArtPathAsync(string id)
    {
        foreach (var source in _sources)
        {
            if (await source.GetCoverArtPathAsync(id) is { } path)
            {
                return path;
            }
        }

        return null;
    }

    // The library to serve for a client-supplied musicFolderId: the single matching source when it names one,
    // otherwise the merged aggregate (no/unknown folder = "all folders"). An explicit loop, not
    // FirstOrDefault — FolderEntry is a struct, so a miss yields default(FolderEntry) (a non-null value with
    // a null Source), which a `is { }` test would wrongly accept.
    public ILibrarySource ForFolder(string? musicFolderId)
    {
        if (int.TryParse(musicFolderId, out var id))
        {
            foreach (var folder in _folders)
            {
                if (folder.Id == id)
                {
                    return folder.Source;
                }
            }
        }

        return this;
    }

    // A stable positive int from the source guid — Subsonic music-folder ids are integers, and this keeps a
    // given source's folder id constant across runs and across which other sources are loaded.
    private static int FolderIdFor(SourceId sourceId)
        => BitConverter.ToInt32(((Guid)sourceId).ToByteArray(), 0) & 0x7FFFFFFF;

    // Which source owns a track — the first whose GetSongAsync resolves it. Lets setRating persist the
    // rating against the right SourceId without the aggregate pretending to have one of its own.
    public async Task<SourceId?> FindOwningSourceAsync(string trackId)
    {
        foreach (var source in _sources)
        {
            if (await source.GetSongAsync(trackId) is not null)
            {
                return source.SourceId;
            }
        }

        return null;
    }

    // Pages a list across the sources as ordered segments: source 0's page (in its own order), then source
    // 1's, and so on. A single source pages natively (unchanged). For several, each source is asked for its
    // own top (offset+size) rows; the concatenation is then sliced to [offset, offset+size). This is stable
    // across pages (no dupes/gaps) without the sources needing to share an ordering key, and it stops as soon
    // as the window is filled — so the second source isn't queried when the first already covers the page.
    private async Task<IReadOnlyList<T>> SegmentPageAsync<T>(
        int size, int offset, Func<ILibrarySource, int, int, Task<IReadOnlyList<T>>> fetch)
    {
        if (size <= 0)
        {
            return [];
        }

        if (_sources.Count == 1)
        {
            return await fetch(_sources[0], size, offset);
        }

        var window = offset + size;
        var combined = new List<T>(window);
        foreach (var source in _sources)
        {
            combined.AddRange(await fetch(source, window, 0));
            if (combined.Count >= window)
            {
                break;
            }
        }

        return combined.Skip(offset).Take(size).ToList();
    }

    // First non-null result across the sources, for nullable value-type lookups (album/artist tuples).
    private async Task<TResult?> FirstAsync<TResult>(Func<ILibrarySource, Task<TResult?>> fetch)
        where TResult : struct
    {
        foreach (var source in _sources)
        {
            if (await fetch(source) is { } result)
            {
                return result;
            }
        }

        return null;
    }

    private readonly record struct FolderEntry(int Id, string Name, ILibrarySource Source);
}