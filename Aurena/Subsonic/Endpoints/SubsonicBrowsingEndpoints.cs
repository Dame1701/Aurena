// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Linq;
using System.Threading.Tasks;
using Aurena.Core.TypedIds;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using static Aurena.Subsonic.SubsonicMappers;
using static Aurena.Subsonic.SubsonicResponseWriter;

namespace Aurena.Subsonic;

// ID3 + folder browsing: the artist index, an artist's albums, and the getMusicDirectory tree a pure
// folder-mode client walks.
internal static class SubsonicBrowsingEndpoints
{
    public static void Map(WebApplication app)
    {
        SubsonicEndpoints.MapTwin(app, "getArtists", GetArtistsAsync);
        SubsonicEndpoints.MapTwin(app, "getIndexes", GetIndexesAsync);
        SubsonicEndpoints.MapTwin(app, "getArtist", GetArtistAsync);
        SubsonicEndpoints.MapTwin(app, "getMusicDirectory", GetMusicDirectoryAsync);
    }

    private static async Task GetArtistsAsync(HttpContext ctx)
    {
        var artists = await ctx.Library().GetArtistsAsync();
        await WriteSubsonicAsync(ctx, Ok() with { Artists = new SubsonicArtistsIndex(BuildIndex(artists)) });
    }

    private static async Task GetIndexesAsync(HttpContext ctx)
    {
        var artists = await ctx.Library().GetArtistsAsync();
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

        // An artist directory lists albums; an album directory lists songs.
        if (ArtistId.TryParse(id, out _))
        {
            var result = await library.GetArtistAsync(id);
            if (result is null)
            {
                await WriteErrorAsync(ctx, 70, "Directory not found");
                return;
            }

            var (artist, albums) = result.Value;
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

        if (AlbumId.TryParse(id, out _))
        {
            var album = await library.GetAlbumAsync(id);
            if (album is null)
            {
                await WriteErrorAsync(ctx, 70, "Directory not found");
                return;
            }

            await WriteSubsonicAsync(ctx, Ok() with
            {
                Directory = new SubsonicDirectory
                {
                    Id = album.Value.Album.Id,
                    Parent = album.Value.Album.ArtistId,
                    Name = album.Value.Album.Name,
                    Child = album.Value.Songs.Select(MapSong).ToArray()
                }
            });
            return;
        }

        // A non-typed id is the music-folder root (getMusicFolders returns id 1); list every artist as a
        // browsable directory so a pure folder-mode client can walk the tree from the top.
        var artists = await library.GetArtistsAsync();
        await WriteSubsonicAsync(ctx, Ok() with
        {
            Directory = new SubsonicDirectory
            {
                Id = id,
                Name = "Aurena Library",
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
