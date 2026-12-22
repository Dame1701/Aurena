// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using static Subsonic.Plugin.SubsonicMappers;
using static Subsonic.Plugin.SubsonicResponseWriter;

namespace Subsonic.Plugin;

// ID3 + folder browsing: the artist index, an artist's albums, and the getMusicDirectory tree a pure
// folder-mode client walks.
internal static class SubsonicBrowsingEndpoints
{
    public static void Map(WebApplication app)
    {
        SubsonicEndpoints.MapTwin(app, "getArtists", GetArtistsAsync);
        SubsonicEndpoints.MapTwin(app, "getIndexes", GetIndexesAsync);
        SubsonicEndpoints.MapTwin(app, "getArtist", GetArtistAsync);
        SubsonicEndpoints.MapTwin(app, "getArtistInfo", GetArtistInfoAsync);
        SubsonicEndpoints.MapTwin(app, "getArtistInfo2", GetArtistInfo2Async);
        SubsonicEndpoints.MapTwin(app, "getMusicDirectory", GetMusicDirectoryAsync);
    }

    // Aurena holds no artist biography / similar-artist / image metadata, but the endpoint must exist: an
    // unmapped route 404s, which clients (DSub) surface as a "Resource not found" popup when browsing an
    // album. A valid empty payload satisfies them. Two endpoints, one shape — getArtistInfo2 is the ID3
    // form, getArtistInfo the folder form.
    private static Task GetArtistInfoAsync(HttpContext ctx)
        => WriteSubsonicAsync(ctx, Ok() with
        {
            ArtistInfo = new SubsonicArtistInfo()
        });

    private static Task GetArtistInfo2Async(HttpContext ctx)
        => WriteSubsonicAsync(ctx, Ok() with
        {
            ArtistInfo2 = new SubsonicArtistInfo()
        });

    private static async Task GetArtistsAsync(HttpContext ctx)
    {
        var artists = await ctx.ScopedLibrary().GetArtistsAsync();
        await WriteSubsonicAsync(ctx, Ok() with
        {
            Artists = new SubsonicArtistsIndex(BuildIndex(artists))
        });
    }

    private static async Task GetIndexesAsync(HttpContext ctx)
    {
        var artists = await ctx.ScopedLibrary().GetArtistsAsync();
        await WriteSubsonicAsync(ctx, Ok() with
        {
            Indexes = new SubsonicIndexes
            {
                LastModified = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                IgnoredArticles = false,
                Index = BuildIndex(artists)
            }
        });
    }

    private static async Task GetArtistAsync(HttpContext ctx)
    {
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null)
        {
            await WriteErrorAsync(ctx, 10, "Required parameter id is missing");
            return;
        }

        var result = await ctx.Library().GetArtistAsync(id);
        if (result is null)
        {
            await WriteErrorAsync(ctx, 70, "Artist not found");
            return;
        }

        var (artist, albums) = result.Value;
        await WriteSubsonicAsync(ctx, Ok() with
        {
            Artist = new SubsonicArtistDto
            {
                Id = artist.Id,
                Name = artist.Name,
                CoverArt = artist.Id,
                AlbumCount = artist.AlbumCount,
                Album = albums.Select(MapAlbum).ToArray()
            }
        });
    }

    private static async Task GetMusicDirectoryAsync(HttpContext ctx)
    {
        var library = ctx.Library();
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null)
        {
            await WriteErrorAsync(ctx, 10, "Required parameter id is missing");
            return;
        }

        // Resolve by asking the library, not by parsing the id's prefix: an album directory lists songs, an
        // artist directory lists albums. Trying getAlbum first keeps this source-agnostic — a retro
        // collection id (rc-) is an album here just like an album-plugin id (al-), so folder-mode clients
        // open retro albums too (the old AlbumId-prefix test rejected rc- and dropped them to the root
        // listing). An artist id (ar-) is an album in no source, so it falls through to the artist branch; a
        // music-folder root id (a bare int) is neither and falls through to the root listing below.
        if (await library.GetAlbumAsync(id) is { } album)
        {
            await WriteSubsonicAsync(ctx, Ok() with
            {
                Directory = new SubsonicDirectory
                {
                    Id = album.Album.Id,
                    Parent = album.Album.ArtistId,
                    Name = album.Album.Name,
                    Child = album.Songs.Select(MapSong).ToArray()
                }
            });
            return;
        }

        if (await library.GetArtistAsync(id) is { } artistResult)
        {
            var (artist, albums) = artistResult;
            await WriteSubsonicAsync(ctx, Ok() with
            {
                Directory = new SubsonicDirectory
                {
                    Id = artist.Id,
                    Name = artist.Name,
                    Child = albums.Select(a => new SubsonicSongDto
                    {
                        Id = a.Id,
                        Parent = artist.Id,
                        IsDir = true,
                        Title = a.Name,
                        Album = a.Name,
                        Artist = a.Artist,
                        ArtistId = a.ArtistId,
                        CoverArt = a.Id,
                        Year = a.Year
                    }).ToArray()
                }
            });
            return;
        }

        // A non-album, non-artist id is a music-folder root (getMusicFolders returns one int id per source):
        // scope the artist listing to that folder's source so a folder-mode client walks just that library,
        // labelled with the folder's name. An unknown/absent id yields the merged aggregate — every artist
        // under the generic library label, as before.
        var scoped = library.ForFolder(id);
        var artists = await scoped.GetArtistsAsync();
        var rootName = ReferenceEquals(scoped, library) ? "Aurena Library" : scoped.DisplayName;
        await WriteSubsonicAsync(ctx, Ok() with
        {
            Directory = new SubsonicDirectory
            {
                Id = id,
                Name = rootName,
                Child = artists.Select(a => new SubsonicSongDto
                {
                    Id = a.Id,
                    Parent = id,
                    IsDir = true,
                    Title = a.Name,
                    Artist = a.Name,
                    ArtistId = a.Id,
                    CoverArt = a.Id
                }).ToArray()
            }
        });
    }
}