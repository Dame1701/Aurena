// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;
using Audora.Core;
using Audora.Core.Configuration;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.Remote;
using Audora.Core.TypedIds;
using Audora.Remote.Dtos;
using Audora.Remote.Sse;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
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
        messageBus.SubscribeAsync<RemoteApiSettingsChangedEvent>(OnSettingsChangedAsync).BindToApplicationLifetime();
        messageBus.SubscribeAsync<AppModeChangedEvent>(OnAppModeChangedAsync).BindToApplicationLifetime();
        messageBus.Subscribe<RemoteApiStateRequestedEvent>(_ => PublishCurrentState()).BindToApplicationLifetime();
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
        _settings.HttpsEnabled = e.HttpsEnabled;
        _settings.CertificatePath = e.CertificatePath;
        _settings.CertificatePassword = e.CertificatePassword;

        await StopKestrelAsync(CancellationToken.None);

        if (e.Enabled)
        {
            await StartKestrelAsync(e.Port, CancellationToken.None);
        }

        PublishCurrentState();
    }

    private Task OnAppModeChangedAsync(AppModeChangedEvent e)
    {
        // Keep the shared settings object in sync so the SSE connection snapshot
        // always reports the current mode to newly connected clients.
        _settings.Mode = e.Mode;
        return Task.CompletedTask;
    }

    private string? ValidateCertificate()
    {
        if (!_settings.HttpsEnabled)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(_settings.CertificatePath))
        {
            return "HTTPS is enabled but no certificate path has been set.";
        }

        if (!File.Exists(_settings.CertificatePath))
        {
            return $"Certificate file not found: {_settings.CertificatePath}";
        }

        try
        {
            using var cert = new X509Certificate2(_settings.CertificatePath, _settings.CertificatePassword);
            if (cert.NotAfter < DateTime.UtcNow)
            {
                return $"Certificate expired on {cert.NotAfter:yyyy-MM-dd}.";
            }
        }
        catch (Exception ex)
        {
            return string.IsNullOrWhiteSpace(_settings.CertificatePassword)
                ? $"Certificate could not be loaded: {ex.Message}"
                : "Certificate could not be loaded — password may be incorrect.";
        }

        return null;
    }

    private async Task StartKestrelAsync(int port, CancellationToken ct)
    {
        if (_settings.HttpsEnabled)
        {
            var certError = ValidateCertificate();
            if (certError is not null)
            {
                _logger.LogError("Remote API HTTPS certificate error: {Error}", certError);
                _parentServices.GetRequiredService<IMemoryMessageBus>()
                    .Publish(new RemoteApiStateChangedEvent(false, port, certError));
                return;
            }
        }

        var builder = WebApplication.CreateBuilder();
        builder.Services.Configure<KestrelServerOptions>(options =>
        {
            if (_settings.HttpsEnabled
                && !string.IsNullOrWhiteSpace(_settings.CertificatePath)
                && File.Exists(_settings.CertificatePath))
            {
                options.ListenAnyIP(port, listenOptions =>
                    listenOptions.UseHttps(_settings.CertificatePath, _settings.CertificatePassword));
            }
            else
            {
                options.ListenAnyIP(port);
            }
        });
        builder.Logging.ClearProviders();

        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, RemoteJsonContext.Default));
        // SSE and the command endpoints are credential-free (Bearer token is a header, not a cookie),
        // so a plain allow-any-origin policy is sufficient.
        builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
            policy.AllowAnyOrigin()
                .AllowAnyHeader()
                .AllowAnyMethod()));
        // Share parent services with Kestrel DI so the hub and relay can use them
        builder.Services.AddSingleton(_parentServices.GetRequiredService<IMemoryMessageBus>());
        builder.Services.AddSingleton(_parentServices.GetRequiredService<IAudioPlayService>());
        builder.Services.AddSingleton(_parentServices.GetRequiredService<IAccentColorResolver>());
        builder.Services.AddSingleton(_settings);
        foreach (var store in _parentServices.GetServices<ITrackStore>())
        {
            builder.Services.AddSingleton<ITrackStore>(store);
        }

        builder.Services.AddSingleton<SseConnectionManager>();
        builder.Services.AddHostedService<SseEventRelay>();

        foreach (var plugin in _parentServices.GetServices<IRemoteApiPlugin>())
        {
            builder.Services.AddSingleton(plugin);
            plugin.ConfigureKestrelServices(builder.Services, _parentServices);
        }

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

        MapPlaybackEndpoints(app, audioService, messageBus, trackStores);
        MapVolumeEndpoints(app, audioService, messageBus);
        MapSearchEndpoints(app, searchProviders);
        MapArtworkEndpoint(app, trackStores);
        MapThemeEndpoint(app, _parentServices.GetRequiredService<IAccentColorResolver>());

        foreach (var plugin in _parentServices.GetServices<IRemoteApiPlugin>())
        {
            plugin.MapEndpoints(app, _parentServices);
        }

        app.MapSse();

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
        PublishCurrentState();
    }

    private void PublishCurrentState()
    {
        _parentServices.GetRequiredService<IMemoryMessageBus>()
            .Publish(new RemoteApiStateChangedEvent(_webApp is not null, _settings.Port));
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

        app.MapPost("/api/playback/play/collection/{id}", async (string id) =>
        {
            if (!Guid.TryParse(id, out var guid))
            {
                return Results.BadRequest("Invalid id format");
            }

            var collection = await ResolveCollectionAsync(guid, trackStores);
            if (collection is null)
            {
                return Results.NotFound();
            }

            PublishBrowse(messageBus, collection);
            messageBus.Publish(new MediaEngineTrackChangedEvent(collection, 0));
            return Results.Ok();
        });

        app.MapPost("/api/playback/play/collection/{id}/track/{trackId}", async (string id, string trackId) =>
        {
            if (!Guid.TryParse(id, out var collectionGuid))
            {
                return Results.BadRequest("Invalid collection id format");
            }

            var collection = await ResolveCollectionAsync(collectionGuid, trackStores);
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

        app.MapPost("/api/browse/collection/{id}", async (string id) =>
        {
            if (!Guid.TryParse(id, out var guid))
            {
                return Results.BadRequest("Invalid id format");
            }

            var collection = await ResolveCollectionAsync(guid, trackStores);
            if (collection is null)
            {
                return Results.NotFound();
            }

            PublishBrowse(messageBus, collection);
            return Results.Ok();
        });
    }

    // Hydrates the collection (with its tracks) on demand — the resident store holds track-less
    // summaries, so browse/play need the shared hydration seam to get a track-bearing collection.
    private static async Task<TrackCollection?> ResolveCollectionAsync(Guid id, List<ITrackStore> trackStores)
    {
        foreach (var store in trackStores)
        {
            var collection = await store.GetHydratedItemAsync(id);
            if (collection is not null)
            {
                return collection;
            }
        }

        return null;
    }

    // The view-change carries the collection so the host only navigates into the Tracks view
    // when the selected plugin owns it (i.e. the user is on the matching tab — e.g. Albums).
    // On any other tab the host ignores the navigation and just updates the collection under
    // the covers, so a remote action never replaces a foreign tab with an empty details panel.
    private static void PublishBrowse(IMemoryMessageBus messageBus, TrackCollection collection)
    {
        messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(collection));
        messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks, collection));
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

    private static void MapThemeEndpoint(WebApplication app, IAccentColorResolver accentResolver)
    {
        app.MapGet("/api/theme", () => Results.Ok(new ThemeStateDto(accentResolver.GetAccentHex())));
    }

    private static void MapVolumeEndpoints(
        WebApplication app,
        IAudioPlayService audioService,
        IMemoryMessageBus messageBus)
    {
        app.MapGet("/api/playback/volume", () =>
            Results.Ok(new VolumeStateDto((int)Math.Round(audioService.Volume * 100), audioService.IsMuted)));

        // The SseEventRelay subscribes to VolumeChangedEvent and broadcasts volume-changed,
        // so publishing on the bus is the single path that reaches connected clients.
        app.MapPost("/api/playback/volume", (SetVolumeRequest body) =>
        {
            audioService.Volume = Math.Clamp(body.Volume, 0f, 100f) / 100f;
            messageBus.Publish(new VolumeChangedEvent(audioService.Volume, audioService.IsMuted));
            return Results.Ok();
        });

        app.MapPost("/api/playback/mute", (SetMuteRequest body) =>
        {
            audioService.IsMuted = body.Muted;
            messageBus.Publish(new VolumeChangedEvent(audioService.Volume, audioService.IsMuted));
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
}