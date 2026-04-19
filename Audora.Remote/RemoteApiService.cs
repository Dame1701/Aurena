// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Configuration;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.Remote;
using Audora.Core.TypedIds;
using Audora.Remote.Dtos;
using Audora.Remote.Hubs;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;

namespace Audora.Remote;

public sealed class RemoteApiService : IHostedService
{
    private readonly ILogger<RemoteApiService> _logger;
    private readonly IServiceProvider _parentServices;
    private readonly RemoteApiSettings _settings;
    private WebApplication? _webApp;

    public RemoteApiService(
        IServiceProvider parentServices,
        RemoteApiSettings settings,
        ILogger<RemoteApiService> logger)
    {
        _parentServices = parentServices;
        _settings = settings;
        _logger = logger;

        var messageBus = parentServices.GetRequiredService<IMemoryMessageBus>();
        _ = messageBus.SubscribeAsync<RemoteApiSettingsChangedEvent>(OnSettingsChangedAsync);
    }

    public async Task StartAsync(CancellationToken ct)
    {
        if (!_settings.Enabled)
        {
            _logger.LogInformation("Remote API disabled — set RemoteApi:Enabled=true to start");
            return;
        }

        await StartKestrelAsync(_settings.Port, ct);
    }

    public async Task StopAsync(CancellationToken ct)
    {
        await StopKestrelAsync(ct);
    }

    private async Task OnSettingsChangedAsync(RemoteApiSettingsChangedEvent e)
    {
        _settings.Enabled = e.Enabled;
        _settings.Port = e.Port;

        await StopKestrelAsync(CancellationToken.None);

        if (e.Enabled)
        {
            await StartKestrelAsync(e.Port, CancellationToken.None);
        }

        _parentServices.GetRequiredService<IMemoryMessageBus>()
            .Publish(new RemoteApiStateChangedEvent(e.Enabled && _webApp is not null, e.Port));
    }

    private async Task StartKestrelAsync(int port, CancellationToken ct)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.Configure<KestrelServerOptions>(options => options.ListenAnyIP(port));
        builder.Logging.ClearProviders();

        builder.Services.AddSignalR();
        // AllowAnyOrigin() is incompatible with AllowCredentials() which SignalR requires.
        // SetIsOriginAllowed(_ => true) allows any origin while still supporting credentials.
        builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
            policy.SetIsOriginAllowed(_ => true)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials()));
        // Share parent services with Kestrel DI so the hub and relay can use them
        builder.Services.AddSingleton(_parentServices.GetRequiredService<IMemoryMessageBus>());
        builder.Services.AddSingleton(_parentServices.GetRequiredService<IAudioPlayService>());
        foreach (var store in _parentServices.GetServices<ITrackStore>())
        {
            builder.Services.AddSingleton<ITrackStore>(store);
        }

        builder.Services.AddHostedService<AudioHubRelay>();

        var app = builder.Build();

        app.UseCors();

        // Angular 19 ng build places output under a browser/ subdirectory.
        var wwwrootPath = Path.Combine(AppContext.BaseDirectory, "wwwroot", "browser");
        if (Directory.Exists(wwwrootPath))
        {
            var fileProvider = new PhysicalFileProvider(wwwrootPath);
            app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = fileProvider });
            app.UseStaticFiles(new StaticFileOptions { FileProvider = fileProvider });
        }

        var audioService = _parentServices.GetRequiredService<IAudioPlayService>();
        var messageBus = _parentServices.GetRequiredService<IMemoryMessageBus>();
        var trackStores = _parentServices.GetServices<ITrackStore>().ToList();
        var searchProviders = _parentServices.GetServices<IRemoteSearchProvider>().ToList();

        var hub = app.Services.GetRequiredService<IHubContext<AudioHub>>();
        MapPlaybackEndpoints(app, audioService, messageBus, trackStores);
        MapVolumeEndpoints(app, audioService, messageBus, hub);
        MapSearchEndpoints(app, searchProviders);
        MapArtworkEndpoint(app, trackStores);

        app.MapHub<AudioHub>("/hubs/audio");

        // SPA fallback: non-API, non-hub requests return index.html so Angular routing works.
        if (Directory.Exists(wwwrootPath))
        {
            app.MapFallbackToFile("index.html", new StaticFileOptions
            {
                FileProvider = new PhysicalFileProvider(wwwrootPath)
            });
        }

        _webApp = app;
        await _webApp.StartAsync(ct);
        _logger.LogInformation("Remote API listening on port {Port}", port);
    }

    private async Task StopKestrelAsync(CancellationToken ct)
    {
        if (_webApp is not null)
        {
            await _webApp.StopAsync(ct);
            await _webApp.DisposeAsync();
            _webApp = null;
        }
    }

    private static void MapPlaybackEndpoints(
        WebApplication app,
        IAudioPlayService audioService,
        IMemoryMessageBus messageBus,
        List<ITrackStore> trackStores)
    {
        app.MapGet("/api/playback/state", () =>
        {
            var track = audioService.GetTrackFromIndex(audioService.PlayingTrackIndex);
            return Results.Ok(new PlaybackStateDto(
                audioService.State.ToString(),
                audioService.PlayingTrackIndex,
                track?.Name,
                audioService.PlayingTrackCollection?.Name,
                audioService.PlayingTrackCollection?.Artist,
                audioService.Position,
                track?.Duration.TotalSeconds));
        });

        app.MapGet("/api/playback/collection", () =>
        {
            var collection = audioService.PlayingTrackCollection;
            if (collection is null)
            {
                return Results.NoContent();
            }

            var artworkUrl = $"/api/artwork/{collection.CollectionId}";

            return Results.Ok(new TrackCollectionDto(
                collection.CollectionId.ToString(),
                collection.Name,
                collection.Artist,
                collection.Year,
                artworkUrl,
                collection.OrderedTracks
                    .Select(t => new TrackDto(t.Id.ToString(), t.Name, t.Index, t.DiscNumber, t.Duration.TotalSeconds))
                    .ToArray()));
        });

        app.MapPost("/api/playback/play", () =>
        {
            audioService.Play();
            return Results.Ok();
        });

        app.MapPost("/api/playback/pause", () =>
        {
            audioService.Pause();
            return Results.Ok();
        });

        app.MapPost("/api/playback/next", () =>
        {
            audioService.SkipNextTrack();
            return Results.Ok();
        });

        app.MapPost("/api/playback/previous", () =>
        {
            audioService.SkipPreviousTrack();
            return Results.Ok();
        });

        app.MapPost("/api/playback/seek", (SeekRequest body) =>
        {
            audioService.Position = Math.Clamp(body.Position, 0f, 100f);
            return Results.Ok();
        });

        app.MapPost("/api/playback/play/collection/{id}", (string id) =>
        {
            if (!Guid.TryParse(id, out var guid))
            {
                return Results.BadRequest("Invalid id format");
            }

            var collection = ResolveCollection(guid, trackStores);
            if (collection is null)
            {
                return Results.NotFound();
            }

            PublishBrowse(messageBus, collection);
            messageBus.Publish(new MediaEngineTrackChangedEvent(collection, 0));
            return Results.Ok();
        });

        app.MapPost("/api/playback/play/collection/{id}/track/{trackId}", (string id, string trackId) =>
        {
            if (!Guid.TryParse(id, out var collectionGuid))
            {
                return Results.BadRequest("Invalid collection id format");
            }

            var collection = ResolveCollection(collectionGuid, trackStores);
            if (collection is null)
            {
                return Results.NotFound();
            }

            TrackId? parsedTrackId = null;
            try
            {
                parsedTrackId = TrackId.Parse(trackId);
            }
            catch
            {
                return Results.BadRequest("Invalid track id format");
            }

            var trackIndex = collection.OrderedTracks.FindIndex(t => t.Id == parsedTrackId);
            if (trackIndex < 0)
            {
                return Results.NotFound();
            }

            PublishBrowse(messageBus, collection);
            messageBus.Publish(new MediaEngineTrackChangedEvent(collection, trackIndex));
            return Results.Ok();
        });

        app.MapPost("/api/browse/collection/{id}", (string id) =>
        {
            if (!Guid.TryParse(id, out var guid))
            {
                return Results.BadRequest("Invalid id format");
            }

            var collection = ResolveCollection(guid, trackStores);
            if (collection is null)
            {
                return Results.NotFound();
            }

            PublishBrowse(messageBus, collection);
            return Results.Ok();
        });
    }

    private static TrackCollection? ResolveCollection(Guid id, List<ITrackStore> trackStores)
    {
        foreach (var store in trackStores)
        {
            var collection = store.GetItem(id);
            if (collection is not null)
            {
                return collection;
            }
        }

        return null;
    }

    private static void PublishBrowse(IMemoryMessageBus messageBus, TrackCollection collection)
    {
        messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(collection));
        messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks));
    }

    private static void MapArtworkEndpoint(WebApplication app, List<ITrackStore> trackStores)
    {
        app.MapGet("/api/artwork/{collectionId}", async (string collectionId) =>
        {
            if (!Guid.TryParse(collectionId, out var guid))
            {
                return Results.BadRequest("Invalid id format");
            }

            TrackCollection? collection = null;
            foreach (var store in trackStores)
            {
                collection = store.GetItem(guid);
                if (collection is not null)
                {
                    break;
                }
            }

            if (collection?.ArtworkPath is null || !File.Exists(collection.ArtworkPath))
            {
                return Results.NotFound();
            }

            var ms = new MemoryStream();
            using (var image = await Image.LoadAsync(collection.ArtworkPath))
            {
                image.Mutate(x => x.Resize(new ResizeOptions
                {
                    Size = new Size(200, 200),
                    Mode = ResizeMode.Crop,
                    Position = AnchorPositionMode.Center
                }));
                await image.SaveAsPngAsync(ms);
            }

            ms.Position = 0;
            return Results.File(ms, "image/png");
        });
    }

    private static void MapVolumeEndpoints(
        WebApplication app,
        IAudioPlayService audioService,
        IMemoryMessageBus messageBus,
        IHubContext<AudioHub> hub)
    {
        app.MapGet("/api/playback/volume", () =>
            Results.Ok(new VolumeStateDto((int)Math.Round(audioService.Volume * 100), audioService.IsMuted)));

        app.MapPost("/api/playback/volume", async (SetVolumeRequest body) =>
        {
            audioService.Volume = Math.Clamp(body.Volume, 0, 100) / 100f;
            var state = new VolumeStateDto((int)Math.Round(audioService.Volume * 100), audioService.IsMuted);
            messageBus.Publish(new VolumeChangedEvent(audioService.Volume, audioService.IsMuted));
            await hub.Clients.All.SendAsync("volume-changed", state);
            return Results.Ok();
        });

        app.MapPost("/api/playback/mute", async (SetMuteRequest body) =>
        {
            audioService.IsMuted = body.Muted;
            var state = new VolumeStateDto((int)Math.Round(audioService.Volume * 100), audioService.IsMuted);
            messageBus.Publish(new VolumeChangedEvent(audioService.Volume, audioService.IsMuted));
            await hub.Clients.All.SendAsync("volume-changed", state);
            return Results.Ok();
        });
    }

    private static void MapSearchEndpoints(
        WebApplication app,
        List<IRemoteSearchProvider> searchProviders)
    {
        app.MapGet("/api/search", async (string q, string? types, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(q))
            {
                return Results.BadRequest("q parameter is required");
            }

            var requestedTypes = types?
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(t => t.ToLowerInvariant())
                .ToHashSet();

            var tasks = searchProviders.Select(p => p.SearchAsync(q, ct));
            var results = await Task.WhenAll(tasks);

            var flat = results.SelectMany(r => r);
            if (requestedTypes is not null)
            {
                flat = flat.Where(r => requestedTypes.Contains(r.Type.ToLowerInvariant()));
            }

            return Results.Ok(flat);
        });
    }

    private record SeekRequest(float Position);

    private record SetVolumeRequest(int Volume);

    private record SetMuteRequest(bool Muted);
}