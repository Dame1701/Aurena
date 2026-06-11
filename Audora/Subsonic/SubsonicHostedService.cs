// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Audora.Core.Configuration;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Subsonic;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Audora.Subsonic;

public class SubsonicHostedService : IHostedService
{
    private readonly ILogger<SubsonicHostedService> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceProvider _serviceProvider;
    private readonly SubsonicSettings _settings;

    private WebApplication? _app;
    private CancellationTokenSource? _cts;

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
            await StartServerAsync(_settings.Port, _settings.Username, _settings.Password);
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
        if (e.Enabled)
        {
            await StartServerAsync(e.Port, e.Username, e.Password);
        }
        else
        {
            _messageBus.Publish(new SubsonicServerStateChangedEvent(SubsonicServerState.Stopped));
        }
    }

    private async Task StartServerAsync(int port, string username, string password)
    {
        _messageBus.Publish(new SubsonicServerStateChangedEvent(SubsonicServerState.Starting));
        try
        {
            _cts = new CancellationTokenSource();
            _app = BuildWebApp(port, username, password);
            await _app.StartAsync(_cts.Token);
            _logger.LogInformation("Subsonic server listening on port {Port}", port);
            _messageBus.Publish(new SubsonicServerStateChangedEvent(SubsonicServerState.Running));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Subsonic server failed to start on port {Port}", port);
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

    private WebApplication BuildWebApp(int port, string username, string password)
    {
        var builder = WebApplication.CreateSlimBuilder(new[] { $"--urls=http://0.0.0.0:{port}" });

        // Suppress ASP.NET Core's own logging to avoid noise in Audora's log output.
        builder.Logging.ClearProviders();

        // Register the plugin services into the web app's own DI container by pulling
        // them from the main app's IServiceProvider (they are singletons there).
        builder.Services.AddSingleton(
            _serviceProvider.GetRequiredService<ISubsonicLibraryService>());
        builder.Services.AddSingleton(
            _serviceProvider.GetRequiredService<ISubsonicPlaylistService>());

        var app = builder.Build();

        UseSubsonicAuth(app, username, password);
        MapSubsonicEndpoints(app);

        return app;
    }

    private void UseSubsonicAuth(WebApplication app, string username, string password)
    {
        app.Use(async (ctx, next) =>
        {
            // Subsonic auth can be:
            //   u=..., p=<plaintext>          (legacy clear)
            //   u=..., p=enc:<hex>            (hex-encoded)
            //   u=..., t=<md5token>, s=<salt> (token auth — not used by AudioMuseAI)

            var q = ctx.Request.Query;
            var u = q["u"].FirstOrDefault();
            var p = q["p"].FirstOrDefault();

            if (u != username)
            {
                await WriteErrorAsync(ctx, 40, "Wrong username or password");
                return;
            }

            // Only validate the password when one is configured.
            // An empty/blank configured password means open access (useful for local dev).
            if (!string.IsNullOrEmpty(password))
            {
                string? provided = null;
                if (p is not null)
                {
                    provided = p.StartsWith("enc:", StringComparison.OrdinalIgnoreCase)
                        ? DecodeHex(p[4..])
                        : p;
                }

                if (provided != password)
                {
                    await WriteErrorAsync(ctx, 40, "Wrong username or password");
                    return;
                }
            }

            await next(ctx);
        });
    }

    private void MapSubsonicEndpoints(WebApplication app)
    {
        app.Map("/rest/ping", ctx => WriteOkAsync(ctx));
        app.Map("/rest/ping.view", ctx => WriteOkAsync(ctx));

        app.Map("/rest/getMusicFolders", GetMusicFoldersAsync);
        app.Map("/rest/getMusicFolders.view", GetMusicFoldersAsync);

        app.Map("/rest/getAlbumList2", GetAlbumList2Async);
        app.Map("/rest/getAlbumList2.view", GetAlbumList2Async);

        app.Map("/rest/getAlbum", GetAlbumAsync);
        app.Map("/rest/getAlbum.view", GetAlbumAsync);

        app.Map("/rest/getSong", GetSongAsync);
        app.Map("/rest/getSong.view", GetSongAsync);

        app.Map("/rest/search3", Search3Async);
        app.Map("/rest/search3.view", Search3Async);

        app.Map("/rest/stream", StreamAsync);
        app.Map("/rest/stream.view", StreamAsync);

        app.Map("/rest/getPlaylists", GetPlaylistsAsync);
        app.Map("/rest/getPlaylists.view", GetPlaylistsAsync);

        app.Map("/rest/createPlaylist", CreatePlaylistAsync);
        app.Map("/rest/createPlaylist.view", CreatePlaylistAsync);

        app.Map("/rest/updatePlaylist", UpdatePlaylistAsync);
        app.Map("/rest/updatePlaylist.view", UpdatePlaylistAsync);

        app.Map("/rest/deletePlaylist", DeletePlaylistAsync);
        app.Map("/rest/deletePlaylist.view", DeletePlaylistAsync);
    }

    // ── Handlers ──────────────────────────────────────────────────────────────

    private static Task GetMusicFoldersAsync(HttpContext ctx)
    {
        return WriteSubsonicAsync(ctx, new SubsonicResponse
        {
            Status = "ok",
            Version = "1.16.1",
            MusicFolders = new SubsonicMusicFolders([new SubsonicMusicFolder(1, "Audora Library")])
        });
    }

    private async Task GetAlbumList2Async(HttpContext ctx)
    {
        var library = ctx.RequestServices.GetRequiredService<ISubsonicLibraryService>();
        var size = int.TryParse(ctx.Request.Query["size"], out var s) ? s : 500;
        var offset = int.TryParse(ctx.Request.Query["offset"], out var o) ? o : 0;

        var albums = await library.GetAlbumListAsync(size, offset);

        await WriteSubsonicAsync(ctx, new SubsonicResponse
        {
            Status = "ok",
            Version = "1.16.1",
            AlbumList2 = new SubsonicAlbumList2(albums.Select(MapAlbum).ToArray())
        });
    }

    private async Task GetAlbumAsync(HttpContext ctx)
    {
        var library = ctx.RequestServices.GetRequiredService<ISubsonicLibraryService>();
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

        await WriteSubsonicAsync(ctx, new SubsonicResponse
        {
            Status = "ok",
            Version = "1.16.1",
            Album = new SubsonicAlbumDto
            {
                Id = album.Id,
                Name = album.Name,
                Artist = album.Artist,
                ArtistId = album.Id,
                SongCount = album.SongCount,
                Duration = album.DurationSeconds,
                Year = album.Year,
                Song = songs.Select(MapSong).ToArray()
            }
        });
    }

    private async Task GetSongAsync(HttpContext ctx)
    {
        var library = ctx.RequestServices.GetRequiredService<ISubsonicLibraryService>();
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

        await WriteSubsonicAsync(ctx, new SubsonicResponse
        {
            Status = "ok",
            Version = "1.16.1",
            Song = MapSong(song)
        });
    }

    private async Task Search3Async(HttpContext ctx)
    {
        var library = ctx.RequestServices.GetRequiredService<ISubsonicLibraryService>();
        var query = ctx.Request.Query["query"].FirstOrDefault() ?? string.Empty;
        var songCount = int.TryParse(ctx.Request.Query["songCount"], out var sc) ? sc : 20;
        var songOffset = int.TryParse(ctx.Request.Query["songOffset"], out var so) ? so : 0;
        var albumCount = int.TryParse(ctx.Request.Query["albumCount"], out var ac) ? ac : 20;
        var albumOffset = int.TryParse(ctx.Request.Query["albumOffset"], out var ao) ? ao : 0;

        var songs = await library.SearchSongsAsync(query, songCount, songOffset);
        var albums = await library.GetAlbumListAsync(albumCount, albumOffset);

        await WriteSubsonicAsync(ctx, new SubsonicResponse
        {
            Status = "ok",
            Version = "1.16.1",
            SearchResult3 = new SubsonicSearchResult3
            {
                Album = albums.Select(MapAlbum).ToArray(),
                Song = songs.Select(MapSong).ToArray()
            }
        });
    }

    private async Task StreamAsync(HttpContext ctx)
    {
        var library = ctx.RequestServices.GetRequiredService<ISubsonicLibraryService>();
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null)
        {
            ctx.Response.StatusCode = 400;
            return;
        }

        var song = await library.GetSongAsync(id);
        if (song is null)
        {
            ctx.Response.StatusCode = 404;
            return;
        }

        var path = song.FilePath;
        if (!File.Exists(path))
        {
            ctx.Response.StatusCode = 404;
            return;
        }

        var ext = Path.GetExtension(path).ToLowerInvariant();
        ctx.Response.ContentType = ext switch
        {
            ".flac" => "audio/flac",
            ".mp3" => "audio/mpeg",
            ".ogg" => "audio/ogg",
            ".m4a" => "audio/mp4",
            ".wav" => "audio/wav",
            ".aac" => "audio/aac",
            ".opus" => "audio/opus",
            _ => "application/octet-stream"
        };

        ctx.Response.ContentLength = new FileInfo(path).Length;
        await ctx.Response.SendFileAsync(path, ctx.RequestAborted);
    }

    private async Task GetPlaylistsAsync(HttpContext ctx)
    {
        var playlists = ctx.RequestServices.GetRequiredService<ISubsonicPlaylistService>();
        var list = await playlists.GetPlaylistsAsync();

        await WriteSubsonicAsync(ctx, new SubsonicResponse
        {
            Status = "ok",
            Version = "1.16.1",
            Playlists = new SubsonicPlaylists(
                list.Select(p => new SubsonicPlaylistDto(p.Id, p.Name, p.SongCount)).ToArray())
        });
    }

    private async Task CreatePlaylistAsync(HttpContext ctx)
    {
        var playlists = ctx.RequestServices.GetRequiredService<ISubsonicPlaylistService>();
        var name = ctx.Request.Query["name"].FirstOrDefault();
        if (name is null)
        {
            await WriteErrorAsync(ctx, 10, "Required parameter name is missing");
            return;
        }

        var songIds = ctx.Request.Query["songId"].Where(s => s is not null).Select(s => s!).ToList();
        var summary = await playlists.CreatePlaylistAsync(name, songIds);

        await WriteSubsonicAsync(ctx, new SubsonicResponse
        {
            Status = "ok",
            Version = "1.16.1",
            Playlist = new SubsonicPlaylistDto(summary.Id, summary.Name, summary.SongCount)
        });
    }

    private async Task UpdatePlaylistAsync(HttpContext ctx)
    {
        var playlists = ctx.RequestServices.GetRequiredService<ISubsonicPlaylistService>();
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
        var playlists = ctx.RequestServices.GetRequiredService<ISubsonicPlaylistService>();
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null)
        {
            await WriteErrorAsync(ctx, 10, "Required parameter id is missing");
            return;
        }

        await playlists.DeletePlaylistAsync(id);
        await WriteOkAsync(ctx);
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static SubsonicAlbumDto MapAlbum(SubsonicAlbumSummary a)
    {
        return new SubsonicAlbumDto
        {
            Id = a.Id,
            Name = a.Name,
            Artist = a.Artist,
            ArtistId = a.Id,
            SongCount = a.SongCount,
            Duration = a.DurationSeconds,
            Year = a.Year
        };
    }

    private static SubsonicSongDto MapSong(SubsonicSong s)
    {
        return new SubsonicSongDto
        {
            Id = s.Id,
            Title = s.Title,
            Artist = s.Artist,
            ArtistId = s.ArtistId,
            AlbumArtist = s.AlbumArtist,
            Album = s.Album,
            AlbumId = s.AlbumId,
            Year = s.Year,
            Duration = s.DurationSeconds,
            Path = s.FilePath,
            IsVideo = false
        };
    }

    private static Task WriteOkAsync(HttpContext ctx)
    {
        return WriteSubsonicAsync(ctx, new SubsonicResponse { Status = "ok", Version = "1.16.1" });
    }

    private static Task WriteErrorAsync(HttpContext ctx, int code, string message)
    {
        return WriteSubsonicAsync(ctx, new SubsonicResponse
        {
            Status = "failed",
            Version = "1.16.1",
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

    private static string DecodeHex(string hex)
    {
        var bytes = new byte[hex.Length / 2];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
        }

        return Encoding.UTF8.GetString(bytes);
    }
}