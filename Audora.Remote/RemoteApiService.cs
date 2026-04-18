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
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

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
            await StartKestrelAsync(e.Port, CancellationToken.None);

        _parentServices.GetRequiredService<IMemoryMessageBus>()
            .Publish(new RemoteApiStateChangedEvent(e.Enabled && _webApp is not null, e.Port));
    }

    private async Task StartKestrelAsync(int port, CancellationToken ct)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.Configure<KestrelServerOptions>(options => options.ListenAnyIP(port));
        builder.Logging.ClearProviders();

        var app = builder.Build();

        var audioService = _parentServices.GetRequiredService<IAudioPlayService>();
        var messageBus = _parentServices.GetRequiredService<IMemoryMessageBus>();
        var trackStores = _parentServices.GetServices<ITrackStore>().ToList();
        var searchProviders = _parentServices.GetServices<IRemoteSearchProvider>().ToList();

        MapPlaybackEndpoints(app, audioService, messageBus, trackStores);
        MapSearchEndpoints(app, searchProviders);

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

        app.MapPost("/api/playback/play/collection/{id}", (string id) =>
        {
            if (!Guid.TryParse(id, out var guid))
                return Results.BadRequest("Invalid id format");

            TrackCollection? collection = null;
            foreach (var store in trackStores)
            {
                collection = store.GetItem(guid);
                if (collection is not null) break;
            }

            if (collection is null)
                return Results.NotFound();

            messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(collection));
            audioService.Play();
            return Results.Ok();
        });

        app.MapPost("/api/playback/play/collection/{id}/track/{trackId}", (string id, string trackId) =>
        {
            if (!Guid.TryParse(id, out var collectionGuid))
                return Results.BadRequest("Invalid collection id format");

            TrackCollection? collection = null;
            foreach (var store in trackStores)
            {
                collection = store.GetItem(collectionGuid);
                if (collection is not null) break;
            }

            if (collection is null)
                return Results.NotFound();

            TrackId? parsedTrackId = null;
            try { parsedTrackId = TrackId.Parse(trackId); }
            catch { return Results.BadRequest("Invalid track id format"); }

            messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(collection, parsedTrackId));
            audioService.Play();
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
                return Results.BadRequest("q parameter is required");

            var requestedTypes = types?
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(t => t.ToLowerInvariant())
                .ToHashSet();

            var tasks = searchProviders
                .Where(p => requestedTypes is null || requestedTypes.Contains(p.ProviderName.ToLowerInvariant()))
                .Select(p => p.SearchAsync(q, ct));

            var results = await Task.WhenAll(tasks);

            return Results.Ok(results.SelectMany(r => r));
        });
    }
}

internal record PlaybackStateDto(
    string State,
    int TrackIndex,
    string? TrackName,
    string? CollectionName,
    string? Artist,
    float Position,
    double? DurationSeconds);
