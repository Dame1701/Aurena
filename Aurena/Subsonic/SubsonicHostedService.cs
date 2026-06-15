// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Subsonic;
using Aurena.Core.TypedIds;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace Aurena.Subsonic;

public class SubsonicHostedService : IHostedService
{
    private const string ApiVersion = "1.16.1";

    // OpenSubsonic extensions Aurena advertises via getOpenSubsonicExtensions. apiKeyAuthentication lets
    // a client authenticate with a single key; transcodeOffset is harmless to claim (we never transcode).
    private static readonly SubsonicOpenExtension[] OpenExtensions =
    [
        new("apiKeyAuthentication", [1]),
        new("transcodeOffset", [1])
    ];

    private static readonly string ServerVersion = ResolveServerVersion();

    private readonly ILogger<SubsonicHostedService> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceProvider _serviceProvider;

    private WebApplication? _app;
    private CancellationTokenSource? _cts;
    private SubsonicSettings _settings;

    public SubsonicHostedService(
        IOptions<SubsonicSettings> settings,
        IMemoryMessageBus messageBus,
        ILogger<SubsonicHostedService> logger,
        IServiceProvider serviceProvider)
    {
        _settings = settings.Value;
        _messageBus = messageBus;
        _logger = logger;
        _serviceProvider = serviceProvider;

        messageBus.SubscribeAsync<SubsonicServerSettingsChangedEvent>(OnSettingsChangedAsync)
            .BindToApplicationLifetime();
        messageBus.Subscribe<SubsonicServerStateRequestedEvent>(_ => PublishCurrentState()).BindToApplicationLifetime();
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_settings.Enabled)
        {
            await StartServerAsync();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await StopServerAsync();
    }

    private void PublishCurrentState()
    {
        var state = _app is not null ? SubsonicServerState.Running : SubsonicServerState.Stopped;
        _messageBus.Publish(new SubsonicServerStateChangedEvent(state));
    }

    private async Task OnSettingsChangedAsync(SubsonicServerSettingsChangedEvent e)
    {
        await StopServerAsync();
        _settings = new SubsonicSettings
        {
            Enabled = e.Enabled,
            Port = e.Port,
            Username = e.Username,
            Password = e.Password,
            ApiKey = e.ApiKey
        };

        if (e.Enabled)
        {
            await StartServerAsync();
        }
        else
        {
            _messageBus.Publish(new SubsonicServerStateChangedEvent(SubsonicServerState.Stopped));
        }
    }

    private async Task StartServerAsync()
    {
        _messageBus.Publish(new SubsonicServerStateChangedEvent(SubsonicServerState.Starting));
        try
        {
            _cts = new CancellationTokenSource();
            _app = BuildWebApp(_settings.Port);
            await _app.StartAsync(_cts.Token);
            _logger.LogInformation("Subsonic server listening on port {Port}", _settings.Port);
            _messageBus.Publish(new SubsonicServerStateChangedEvent(SubsonicServerState.Running));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Subsonic server failed to start on port {Port}", _settings.Port);
            _messageBus.Publish(new SubsonicServerStateChangedEvent(SubsonicServerState.Failed, ex.Message));
        }
    }

    private async Task StopServerAsync()
    {
        if (_app is null)
        {
            return;
        }

        try
        {
            _cts?.Cancel();
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error stopping Subsonic server");
        }
        finally
        {
            _app = null;
            _cts = null;
        }
    }

    private WebApplication BuildWebApp(int port)
    {
        var builder = WebApplication.CreateSlimBuilder(new[] { $"--urls=http://0.0.0.0:{port}" });

        // Suppress ASP.NET Core's own logging to avoid noise in Aurena's log output.
        builder.Logging.ClearProviders();

        // Bridge the plugin singletons from the main app container into the web app's container.
        builder.Services.AddSingleton(_serviceProvider.GetRequiredService<ISubsonicLibraryService>());
        builder.Services.AddSingleton(_serviceProvider.GetRequiredService<ISubsonicPlaylistService>());
        builder.Services.AddSingleton(_serviceProvider.GetRequiredService<IRatingService>());

        var app = builder.Build();

        UseRequestLogging(app);
        UseSubsonicAuth(app);
        MapSubsonicEndpoints(app);

        return app;
    }

    // ── Request logging ───────────────────────────────────────────────────────────

    // Logs every /rest call through Aurena's own logger (which is injected from the main container, so
    // it survives the web app's ClearProviders). This is the window into what a client actually asks
    // for — invaluable when a client reports "synced, 0 results" but you can't tell which endpoints it
    // hit. Secrets in the query string are redacted.
    private void UseRequestLogging(WebApplication app)
    {
        app.Use(async (ctx, next) =>
        {
            var path = ctx.Request.Path.Value ?? string.Empty;
            if (!path.StartsWith("/rest/", StringComparison.OrdinalIgnoreCase))
            {
                await next(ctx);
                return;
            }

            _logger.LogInformation("Subsonic <- {Method} {Path} {Query}",
                ctx.Request.Method, path, RedactSecrets(ctx.Request.QueryString.Value));
            await next(ctx);
            _logger.LogInformation("Subsonic -> {Status} {Path}", ctx.Response.StatusCode, path);
        });
    }

    private static string RedactSecrets(string? queryString)
    {
        if (string.IsNullOrEmpty(queryString))
        {
            return string.Empty;
        }

        // Strip the values of credential params so the log is safe to share.
        foreach (var key in (string[])["p", "t", "s", "apiKey"])
        {
            var pattern = $"(?i)([?&]{key}=)[^&]*";
            queryString = Regex.Replace(queryString, pattern, "$1***");
        }

        return queryString;
    }

    // ── Auth ────────────────────────────────────────────────────────────────────

    private void UseSubsonicAuth(WebApplication app)
    {
        app.Use(async (ctx, next) =>
        {
            // getOpenSubsonicExtensions is explicitly unauthenticated per the OpenSubsonic spec so a
            // client can discover capabilities before logging in.
            if (ctx.Request.Path.Value?.Contains("getOpenSubsonicExtensions", StringComparison.OrdinalIgnoreCase)
                == true)
            {
                await next(ctx);
                return;
            }

            var (ok, code, message) = Authenticate(ctx.Request.Query);
            if (!ok)
            {
                await WriteErrorAsync(ctx, code, message);
                return;
            }

            await next(ctx);
        });
    }

    // Subsonic / OpenSubsonic auth, in priority order:
    //   apiKey=<key>                  (OpenSubsonic apiKeyAuthentication extension)
    //   u=..., t=md5(pwd+salt), s=salt (token auth — the universal client default, incl. Symfonium)
    //   u=..., p=<plaintext|enc:hex>   (legacy clear)
    // A blank configured password means open access for u/p/token (useful for local dev); apiKey still
    // requires an exact match when one is configured.
    private (bool Ok, int Code, string Message) Authenticate(IQueryCollection q)
    {
        var apiKey = q["apiKey"].FirstOrDefault();
        if (!string.IsNullOrEmpty(apiKey))
        {
            if (!string.IsNullOrEmpty(_settings.ApiKey) && apiKey == _settings.ApiKey)
            {
                return (true, 0, string.Empty);
            }

            return (false, 44, "Invalid API key");
        }

        if (q["u"].FirstOrDefault() != _settings.Username)
        {
            return (false, 40, "Wrong username or password");
        }

        if (string.IsNullOrEmpty(_settings.Password))
        {
            return (true, 0, string.Empty);
        }

        var token = q["t"].FirstOrDefault();
        var salt = q["s"].FirstOrDefault();
        if (token is not null && salt is not null)
        {
            var expected = Md5Hex(_settings.Password + salt);
            return string.Equals(token, expected, StringComparison.OrdinalIgnoreCase)
                ? (true, 0, string.Empty)
                : (false, 40, "Wrong username or password");
        }

        var p = q["p"].FirstOrDefault();
        var provided = p is not null && p.StartsWith("enc:", StringComparison.OrdinalIgnoreCase)
            ? DecodeHex(p[4..])
            : p;

        return provided == _settings.Password
            ? (true, 0, string.Empty)
            : (false, 40, "Wrong username or password");
    }

    // ── Endpoint map ──────────────────────────────────────────────────────────────

    private void MapSubsonicEndpoints(WebApplication app)
    {
        Map(app, "ping", WriteOkAsync);
        Map(app, "getLicense", GetLicenseAsync);
        Map(app, "getOpenSubsonicExtensions", GetOpenSubsonicExtensionsAsync);
        Map(app, "getUser", GetUserAsync);
        Map(app, "getMusicFolders", GetMusicFoldersAsync);
        Map(app, "getScanStatus", GetScanStatusAsync);
        Map(app, "startScan", GetScanStatusAsync);

        Map(app, "getArtists", GetArtistsAsync);
        Map(app, "getIndexes", GetIndexesAsync);
        Map(app, "getArtist", GetArtistAsync);
        Map(app, "getMusicDirectory", GetMusicDirectoryAsync);

        Map(app, "getAlbumList", GetAlbumListAsync);
        Map(app, "getAlbumList2", GetAlbumList2Async);
        Map(app, "getAlbum", GetAlbumAsync);
        Map(app, "getSong", GetSongAsync);

        Map(app, "getGenres", GetGenresAsync);
        Map(app, "getSongsByGenre", GetSongsByGenreAsync);

        Map(app, "search2", Search2Async);
        Map(app, "search3", Search3Async);

        Map(app, "getStarred", GetStarredAsync);
        Map(app, "getStarred2", GetStarred2Async);
        Map(app, "star", WriteOkAsync);
        Map(app, "unstar", WriteOkAsync);
        Map(app, "setRating", SetRatingAsync);
        Map(app, "scrobble", WriteOkAsync);

        Map(app, "getNowPlaying", GetNowPlayingAsync);
        Map(app, "getVideos", GetVideosAsync);
        Map(app, "getBookmarks", GetBookmarksAsync);

        Map(app, "stream", StreamAsync);
        Map(app, "download", StreamAsync);
        Map(app, "getCoverArt", GetCoverArtAsync);

        Map(app, "getPlaylists", GetPlaylistsAsync);
        Map(app, "getPlaylist", GetPlaylistAsync);
        Map(app, "createPlaylist", CreatePlaylistAsync);
        Map(app, "updatePlaylist", UpdatePlaylistAsync);
        Map(app, "deletePlaylist", DeletePlaylistAsync);
    }

    // Subsonic clients call either /rest/name or /rest/name.view; map both.
    private static void Map(WebApplication app, string name, RequestDelegate handler)
    {
        app.Map($"/rest/{name}", handler);
        app.Map($"/rest/{name}.view", handler);
    }

    // ── Handlers: system ──────────────────────────────────────────────────────────

    private Task GetLicenseAsync(HttpContext ctx)
    {
        return WriteSubsonicAsync(ctx, Ok() with { License = new SubsonicLicense(true, _settings.Username) });
    }

    private Task GetOpenSubsonicExtensionsAsync(HttpContext ctx)
    {
        return WriteSubsonicAsync(ctx, Ok() with { OpenSubsonicExtensions = OpenExtensions });
    }

    private Task GetUserAsync(HttpContext ctx)
    {
        return WriteSubsonicAsync(ctx, Ok() with { User = new SubsonicUser { Username = _settings.Username } });
    }

    private Task GetMusicFoldersAsync(HttpContext ctx)
    {
        return WriteSubsonicAsync(ctx, Ok() with
        {
            MusicFolders = new SubsonicMusicFolders([new SubsonicMusicFolder(1, "Aurena Library")])
        });
    }

    // The library is always current (Aurena scans it itself), so report a finished, non-scanning state.
    // Clients that gate sync on this then proceed to browse.
    private Task GetScanStatusAsync(HttpContext ctx)
    {
        return WriteSubsonicAsync(ctx, Ok() with { ScanStatus = new SubsonicScanStatus(false, null) });
    }

    // ── Handlers: browsing (ID3) ────────────────────────────────────────────────

    private async Task GetArtistsAsync(HttpContext ctx)
    {
        var library = Library(ctx);
        var artists = await library.GetArtistsAsync();
        await WriteSubsonicAsync(ctx, Ok() with { Artists = new SubsonicArtistsIndex(BuildIndex(artists)) });
    }

    private async Task GetIndexesAsync(HttpContext ctx)
    {
        var library = Library(ctx);
        var artists = await library.GetArtistsAsync();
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

    private async Task GetArtistAsync(HttpContext ctx)
    {
        var library = Library(ctx);
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null)
        {
            await WriteErrorAsync(ctx, 10, "Required parameter id is missing");
            return;
        }

        var result = await library.GetArtistAsync(id);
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

    private async Task GetMusicDirectoryAsync(HttpContext ctx)
    {
        var library = Library(ctx);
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

    // ── Handlers: albums / songs ─────────────────────────────────────────────────

    private async Task GetAlbumListAsync(HttpContext ctx)
    {
        var albums = await QueryAlbumListAsync(ctx);
        await WriteSubsonicAsync(ctx, Ok() with { AlbumList = new SubsonicAlbumList(albums) });
    }

    private async Task GetAlbumList2Async(HttpContext ctx)
    {
        var albums = await QueryAlbumListAsync(ctx);
        await WriteSubsonicAsync(ctx, Ok() with { AlbumList2 = new SubsonicAlbumList2(albums) });
    }

    private async Task<SubsonicAlbumDto[]> QueryAlbumListAsync(HttpContext ctx)
    {
        var library = Library(ctx);
        var q = ctx.Request.Query;
        var type = q["type"].FirstOrDefault() ?? "alphabeticalByName";
        var size = ParseInt(q["size"], 500);
        var offset = ParseInt(q["offset"], 0);
        var genre = q["genre"].FirstOrDefault();
        int? fromYear = int.TryParse(q["fromYear"], out var fy) ? fy : null;
        int? toYear = int.TryParse(q["toYear"], out var ty) ? ty : null;

        var albums = await library.GetAlbumListAsync(type, size, offset, genre, fromYear, toYear);
        return albums.Select(MapAlbum).ToArray();
    }

    private async Task GetAlbumAsync(HttpContext ctx)
    {
        var library = Library(ctx);
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null)
        {
            await WriteErrorAsync(ctx, 10, "Required parameter id is missing");
            return;
        }

        var result = await library.GetAlbumAsync(id);
        if (result is null)
        {
            await WriteErrorAsync(ctx, 70, "Album not found");
            return;
        }

        var (album, songs) = result.Value;
        await WriteSubsonicAsync(ctx, Ok() with
        {
            Album = MapAlbum(album) with { Song = songs.Select(MapSong).ToArray() }
        });
    }

    private async Task GetSongAsync(HttpContext ctx)
    {
        var library = Library(ctx);
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null)
        {
            await WriteErrorAsync(ctx, 10, "Required parameter id is missing");
            return;
        }

        var song = await library.GetSongAsync(id);
        if (song is null)
        {
            await WriteErrorAsync(ctx, 70, "Song not found");
            return;
        }

        await WriteSubsonicAsync(ctx, Ok() with { Song = MapSong(song) });
    }

    // ── Handlers: genres ──────────────────────────────────────────────────────────

    private async Task GetGenresAsync(HttpContext ctx)
    {
        var library = Library(ctx);
        var genres = await library.GetGenresAsync();
        await WriteSubsonicAsync(ctx, Ok() with
        {
            Genres = new SubsonicGenres(genres
                .Select(g => new SubsonicGenreDto
                    { Value = g.Name, SongCount = g.SongCount, AlbumCount = g.AlbumCount })
                .ToArray())
        });
    }

    private async Task GetSongsByGenreAsync(HttpContext ctx)
    {
        var library = Library(ctx);
        var genre = ctx.Request.Query["genre"].FirstOrDefault();
        if (genre is null)
        {
            await WriteErrorAsync(ctx, 10, "Required parameter genre is missing");
            return;
        }

        var count = ParseInt(ctx.Request.Query["count"], 10);
        var offset = ParseInt(ctx.Request.Query["offset"], 0);
        var songs = await library.GetSongsByGenreAsync(genre, count, offset);
        await WriteSubsonicAsync(ctx, Ok() with
        {
            SongsByGenre = new SubsonicSongsByGenre(songs.Select(MapSong).ToArray())
        });
    }

    // ── Handlers: search ──────────────────────────────────────────────────────────

    private async Task Search2Async(HttpContext ctx)
    {
        var (artists, albums, songs) = await SearchAsync(ctx);
        await WriteSubsonicAsync(ctx, Ok() with
        {
            SearchResult2 = new SubsonicSearchResult2 { Artist = artists, Album = albums, Song = songs }
        });
    }

    private async Task Search3Async(HttpContext ctx)
    {
        var (artists, albums, songs) = await SearchAsync(ctx);
        await WriteSubsonicAsync(ctx, Ok() with
        {
            SearchResult3 = new SubsonicSearchResult3 { Artist = artists, Album = albums, Song = songs }
        });
    }

    private async Task<(SubsonicArtistEntry[] Artists, SubsonicAlbumDto[] Albums, SubsonicSongDto[] Songs)>
        SearchAsync(HttpContext ctx)
    {
        var library = Library(ctx);
        var q = ctx.Request.Query;
        var query = q["query"].FirstOrDefault() ?? string.Empty;

        var artists = await library.SearchArtistsAsync(query,
            ParseInt(q["artistCount"], 20), ParseInt(q["artistOffset"], 0));
        var albums = await library.SearchAlbumsAsync(query,
            ParseInt(q["albumCount"], 20), ParseInt(q["albumOffset"], 0));
        var songs = await library.SearchSongsAsync(query,
            ParseInt(q["songCount"], 20), ParseInt(q["songOffset"], 0));

        return (
            artists.Select(MapArtistEntry).ToArray(),
            albums.Select(MapAlbum).ToArray(),
            songs.Select(MapSong).ToArray());
    }

    // ── Handlers: favourites / rating ─────────────────────────────────────────────

    private Task GetStarredAsync(HttpContext ctx)
    {
        return WriteSubsonicAsync(ctx, Ok() with { Starred = new SubsonicStarred() });
    }

    private Task GetStarred2Async(HttpContext ctx)
    {
        return WriteSubsonicAsync(ctx, Ok() with { Starred2 = new SubsonicStarred() });
    }

    private async Task SetRatingAsync(HttpContext ctx)
    {
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null || !int.TryParse(ctx.Request.Query["rating"], out var rating))
        {
            await WriteErrorAsync(ctx, 10, "Required parameter is missing");
            return;
        }

        // Subsonic ratings target songs; Aurena rates album tracks (SourceId "album").
        if (TrackId.TryParse(id, out var trackId))
        {
            var ratings = ctx.RequestServices.GetRequiredService<IRatingService>();
            await ratings.SetRatingAsync("album", trackId, rating);
        }

        await WriteOkAsync(ctx);
    }

    private Task GetNowPlayingAsync(HttpContext ctx)
    {
        return WriteSubsonicAsync(ctx, Ok() with { NowPlaying = new SubsonicNowPlaying([]) });
    }

    private Task GetVideosAsync(HttpContext ctx)
    {
        return WriteSubsonicAsync(ctx, Ok() with { Videos = new SubsonicVideos([]) });
    }

    private Task GetBookmarksAsync(HttpContext ctx)
    {
        return WriteSubsonicAsync(ctx, Ok() with { Bookmarks = new SubsonicBookmarks([]) });
    }

    // ── Handlers: media ───────────────────────────────────────────────────────────

    private async Task StreamAsync(HttpContext ctx)
    {
        var library = Library(ctx);
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null)
        {
            ctx.Response.StatusCode = 400;
            return;
        }

        var song = await library.GetSongAsync(id);
        if (song is null || !File.Exists(song.FilePath))
        {
            ctx.Response.StatusCode = 404;
            return;
        }

        ctx.Response.ContentType = ContentTypeFor(Path.GetExtension(song.FilePath));
        ctx.Response.ContentLength = new FileInfo(song.FilePath).Length;
        await ctx.Response.SendFileAsync(song.FilePath, ctx.RequestAborted);
    }

    private async Task GetCoverArtAsync(HttpContext ctx)
    {
        var library = Library(ctx);
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null)
        {
            ctx.Response.StatusCode = 400;
            return;
        }

        var path = await library.GetCoverArtPathAsync(id);
        if (path is null || !File.Exists(path))
        {
            ctx.Response.StatusCode = 404;
            return;
        }

        ctx.Response.ContentType = ContentTypeFor(Path.GetExtension(path));
        ctx.Response.ContentLength = new FileInfo(path).Length;
        await ctx.Response.SendFileAsync(path, ctx.RequestAborted);
    }

    // ── Handlers: playlists ───────────────────────────────────────────────────────

    private async Task GetPlaylistsAsync(HttpContext ctx)
    {
        var playlists = Playlists(ctx);
        var list = await playlists.GetPlaylistsAsync();
        await WriteSubsonicAsync(ctx, Ok() with
        {
            Playlists = new SubsonicPlaylists(list.Select(MapPlaylistSummary).ToArray())
        });
    }

    private async Task GetPlaylistAsync(HttpContext ctx)
    {
        var playlists = Playlists(ctx);
        var library = Library(ctx);
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null)
        {
            await WriteErrorAsync(ctx, 10, "Required parameter id is missing");
            return;
        }

        var detail = await playlists.GetPlaylistAsync(id);
        if (detail is null)
        {
            await WriteErrorAsync(ctx, 70, "Playlist not found");
            return;
        }

        // Resolve each song id to a full song; ids from a source other than the album library
        // (or since-deleted tracks) simply drop out.
        var entries = new List<SubsonicSongDto>();
        foreach (var songId in detail.SongIds)
        {
            var song = await library.GetSongAsync(songId);
            if (song is not null)
            {
                entries.Add(MapSong(song));
            }
        }

        await WriteSubsonicAsync(ctx, Ok() with
        {
            Playlist = new SubsonicPlaylistDto
            {
                Id = detail.Id,
                Name = detail.Name,
                SongCount = entries.Count,
                Duration = entries.Sum(e => e.Duration),
                Owner = _settings.Username,
                Entry = entries
            }
        });
    }

    private async Task CreatePlaylistAsync(HttpContext ctx)
    {
        var playlists = Playlists(ctx);
        var name = ctx.Request.Query["name"].FirstOrDefault();
        if (name is null)
        {
            await WriteErrorAsync(ctx, 10, "Required parameter name is missing");
            return;
        }

        var songIds = ctx.Request.Query["songId"].Where(s => s is not null).Select(s => s!).ToList();
        var summary = await playlists.CreatePlaylistAsync(name, songIds);
        await WriteSubsonicAsync(ctx, Ok() with { Playlist = MapPlaylistSummary(summary) });
    }

    private async Task UpdatePlaylistAsync(HttpContext ctx)
    {
        var playlists = Playlists(ctx);
        var playlistId = ctx.Request.Query["playlistId"].FirstOrDefault();
        if (playlistId is null)
        {
            await WriteErrorAsync(ctx, 10, "Required parameter playlistId is missing");
            return;
        }

        var songIds = ctx.Request.Query["songIdToAdd"].Where(s => s is not null).Select(s => s!).ToList();
        await playlists.UpdatePlaylistAsync(playlistId, songIds);
        await WriteOkAsync(ctx);
    }

    private async Task DeletePlaylistAsync(HttpContext ctx)
    {
        var playlists = Playlists(ctx);
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null)
        {
            await WriteErrorAsync(ctx, 10, "Required parameter id is missing");
            return;
        }

        await playlists.DeletePlaylistAsync(id);
        await WriteOkAsync(ctx);
    }

    // ── Mapping ───────────────────────────────────────────────────────────────────

    private static SubsonicAlbumDto MapAlbum(SubsonicAlbumSummary a)
    {
        return new SubsonicAlbumDto
        {
            Id = a.Id,
            Name = a.Name,
            Artist = a.Artist,
            ArtistId = a.ArtistId,
            CoverArt = a.Id,
            SongCount = a.SongCount,
            Duration = a.DurationSeconds,
            Year = a.Year,
            Created = FormatDate(a.Created),
            Genres = MapGenres(a.Genres),
            Genre = a.Genres.FirstOrDefault(),
            MusicBrainzId = a.MusicBrainzId
        };
    }

    private static SubsonicSongDto MapSong(SubsonicSong s)
    {
        var suffix = Path.GetExtension(s.FilePath).TrimStart('.').ToLowerInvariant();
        return new SubsonicSongDto
        {
            Id = s.Id,
            Parent = s.AlbumId,
            IsDir = false,
            Title = s.Title,
            Artist = s.Artist,
            ArtistId = s.ArtistId,
            AlbumArtist = s.AlbumArtist,
            Album = s.Album,
            AlbumId = s.AlbumId,
            CoverArt = s.AlbumId,
            Year = s.Year,
            Track = s.TrackNumber,
            DiscNumber = s.DiscNumber,
            Duration = s.DurationSeconds,
            Size = s.SizeBytes,
            Suffix = suffix,
            ContentType = ContentTypeFor("." + suffix),
            Path = s.FilePath,
            Created = FormatDate(s.Created),
            Genres = MapGenres(s.Genres),
            Genre = s.Genres.FirstOrDefault(),
            MusicBrainzId = s.MusicBrainzId,
            IsVideo = false
        };
    }

    private static IReadOnlyList<SubsonicItemGenre>? MapGenres(IReadOnlyList<string> genres)
    {
        return genres.Count > 0 ? genres.Select(g => new SubsonicItemGenre(g)).ToArray() : null;
    }

    private static SubsonicArtistEntry MapArtistEntry(SubsonicArtist a)
    {
        return new SubsonicArtistEntry { Id = a.Id, Name = a.Name, CoverArt = a.Id, AlbumCount = a.AlbumCount };
    }

    private static SubsonicPlaylistDto MapPlaylistSummary(SubsonicPlaylistSummary p)
    {
        return new SubsonicPlaylistDto { Id = p.Id, Name = p.Name, SongCount = p.SongCount };
    }

    private static List<SubsonicIndexEntry> BuildIndex(IReadOnlyList<SubsonicArtist> artists)
    {
        return artists
            .GroupBy(a => IndexKeyFor(a.Name))
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new SubsonicIndexEntry(g.Key, g.Select(MapArtistEntry).ToArray()))
            .ToList();
    }

    private static string IndexKeyFor(string name)
    {
        var first = name.TrimStart().FirstOrDefault();
        return char.IsLetter(first) ? char.ToUpperInvariant(first).ToString() : "#";
    }

    // ── Response helpers ──────────────────────────────────────────────────────────

    private static ISubsonicLibraryService Library(HttpContext ctx)
    {
        return ctx.RequestServices.GetRequiredService<ISubsonicLibraryService>();
    }

    private static ISubsonicPlaylistService Playlists(HttpContext ctx)
    {
        return ctx.RequestServices.GetRequiredService<ISubsonicPlaylistService>();
    }

    private static SubsonicResponse Ok()
    {
        return new SubsonicResponse { Status = "ok", Version = ApiVersion, ServerVersion = ServerVersion };
    }

    private static Task WriteOkAsync(HttpContext ctx)
    {
        return WriteSubsonicAsync(ctx, Ok());
    }

    private static Task WriteErrorAsync(HttpContext ctx, int code, string message)
    {
        return WriteSubsonicAsync(ctx, new SubsonicResponse
        {
            Status = "failed",
            Version = ApiVersion,
            ServerVersion = ServerVersion,
            Error = new SubsonicError(code, message)
        });
    }

    private static async Task WriteSubsonicAsync(HttpContext ctx, SubsonicResponse response)
    {
        ctx.Response.ContentType = "application/json; charset=utf-8";
        var envelope = new SubsonicEnvelope(response);
        await ctx.Response.WriteAsync(
            JsonSerializer.Serialize(envelope, SubsonicJsonContext.Default.SubsonicEnvelope));
    }

    private static int ParseInt(StringValues value, int fallback)
    {
        return int.TryParse(value.FirstOrDefault(), out var parsed) ? parsed : fallback;
    }

    // Returns null (so the field is omitted) for an unset/implausible DateAdded — emitting a
    // year-0001 "created" makes strict OpenSubsonic clients reject the whole entry.
    private static string? FormatDate(DateTime value)
    {
        if (value.Year < 1900)
        {
            return null;
        }

        var utc = value.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
            : value.ToUniversalTime();
        return utc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
    }

    private static string ContentTypeFor(string extension)
    {
        return extension.ToLowerInvariant() switch
        {
            ".flac" => "audio/flac",
            ".mp3" => "audio/mpeg",
            ".ogg" => "audio/ogg",
            ".m4a" => "audio/mp4",
            ".wav" => "audio/wav",
            ".aac" => "audio/aac",
            ".opus" => "audio/opus",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "application/octet-stream"
        };
    }

    private static string Md5Hex(string input)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexStringLower(hash);
    }

    private static string DecodeHex(string hex)
    {
        var bytes = new byte[hex.Length / 2];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
        }

        return Encoding.UTF8.GetString(bytes);
    }

    private static string ResolveServerVersion()
    {
        var informational = Assembly.GetEntryAssembly()?
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        // Strip the "+<git-sha>" build metadata suffix; Subsonic clients want a plain version.
        var plus = informational?.IndexOf('+') ?? -1;
        return plus > 0 ? informational![..plus] : informational ?? "1.0.0";
    }
}