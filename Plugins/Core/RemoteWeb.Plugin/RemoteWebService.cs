// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Net;
using System.Security.Cryptography.X509Certificates;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Remote;
using Aurena.Remote;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RemoteWeb.Plugin.Events;
using RemoteWeb.Plugin.Sse;

namespace RemoteWeb.Plugin;

internal sealed class RemoteWebService : IHostedService
{
    private readonly ILogger<RemoteWebService> _logger;
    private readonly IServiceProvider _parentServices;
    private readonly RemoteWebSettings _settings;
    private readonly RemoteWebShellState _shellState = new();
    private WebApplication? _webApp;

    public RemoteWebService(
        IServiceProvider parentServices,
        RemoteWebSettings settings,
        ILogger<RemoteWebService> logger)
    {
        _parentServices = parentServices;
        _settings = settings;
        _logger = logger;

        var messageBus = parentServices.GetRequiredService<IMemoryMessageBus>();
        messageBus.SubscribeAsync<RemoteWebSettingsChangedEvent>(OnSettingsChangedAsync);
        messageBus.SubscribeAsync<ShellModeChangedEvent>(OnShellModeChangedAsync);
        messageBus.Subscribe<RemoteWebStateRequestedEvent>(_ => PublishCurrentState());
    }

    public async Task StartAsync(CancellationToken ct)
    {
        if (!_settings.Enabled)
        {
            _logger.LogInformation("Remote Web disabled — set RemoteWeb:Enabled=true to start");
            return;
        }

        await StartKestrelAsync(_settings.Port, ct);
    }

    public async Task StopAsync(CancellationToken ct)
    {
        await StopKestrelAsync(ct);
    }

    private async Task OnSettingsChangedAsync(RemoteWebSettingsChangedEvent e)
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

    private Task OnShellModeChangedAsync(ShellModeChangedEvent e)
    {
        // Track the current mode id so the SSE connection snapshot always reports it to newly connected
        // clients. Null mode = the standard player shell.
        _shellState.CurrentModeId = e.Mode?.Id ?? "player";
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
            using var cert = X509CertificateLoader.LoadPkcs12FromFile(_settings.CertificatePath, _settings.CertificatePassword);
            if (cert.NotAfter < DateTime.UtcNow)
            {
                return $"Certificate expired on {cert.NotAfter:yyyy-MM-dd}.";
            }
        }
        catch (Exception)
        {
            return string.IsNullOrWhiteSpace(_settings.CertificatePassword)
                ? "Certificate could not be loaded — it may need a password, or the file may be damaged."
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
                _logger.LogError("Remote Web HTTPS certificate error: {Error}", certError);
                _parentServices.GetRequiredService<IMemoryMessageBus>()
                    .Publish(new RemoteWebStateChangedEvent(false, port, certError));
                return;
            }
        }

        var builder = WebApplication.CreateBuilder();
        builder.Services.Configure<KestrelServerOptions>(options =>
        {
            // Bind IPv4 (0.0.0.0) explicitly rather than ListenAnyIP, which listens on IPv6 `::`
            // in dual-stack mode. On macOS, accepting an IPv4 connection on a dual-stack socket
            // yields an IPv4-mapped peer address whose sockaddr size trips a runtime bug
            // (IPEndPoint.Create throws "invalid size" inside the accept completion callback, on a
            // threadpool thread below Kestrel — uncatchable, so it aborts the process). Loopback is
            // unaffected; a phone connecting over IPv4 hit it. Remote control is LAN-only (IPv4).
            if (_settings.HttpsEnabled
                && !string.IsNullOrWhiteSpace(_settings.CertificatePath)
                && File.Exists(_settings.CertificatePath))
            {
                options.Listen(IPAddress.Any, port, listenOptions =>
                    listenOptions.UseHttps(_settings.CertificatePath, _settings.CertificatePassword));
            }
            else
            {
                options.Listen(IPAddress.Any, port);
            }
        });
        builder.Logging.ClearProviders();

        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, RemoteWebJsonContext.Default));
        // SSE and the command endpoints are credential-free (Bearer token is a header, not a cookie),
        // so a plain allow-any-origin policy is sufficient.
        builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
            policy.AllowAnyOrigin()
                .AllowAnyHeader()
                .AllowAnyMethod()));
        // Share parent services with Kestrel DI so the hub and relay can use them
        builder.Services.AddSingleton(_parentServices.GetRequiredService<IMemoryMessageBus>());
        builder.Services.AddSingleton(_parentServices.GetRequiredService<IAudioPlayService>());
        builder.Services.AddSingleton(_parentServices.GetRequiredService<IAccentColourResolver>());
        builder.Services.AddSingleton(_settings);
        builder.Services.AddSingleton(_shellState);
        foreach (var store in _parentServices.GetServices<ITrackStore>())
        {
            builder.Services.AddSingleton<ITrackStore>(store);
        }

        builder.Services.AddSingleton<SseConnectionManager>();
        // Expose the connection manager generically so plugins (in their ConfigureKestrelServices) can
        // broadcast their own SSE events without referencing the server's internals.
        builder.Services.AddSingleton<IRemoteBroadcaster>(sp => sp.GetRequiredService<SseConnectionManager>());
        builder.Services.AddHostedService<SseEventRelay>();

        foreach (var plugin in _parentServices.GetServices<IRemoteApiPlugin>())
        {
            builder.Services.AddSingleton(plugin);
            plugin.ConfigureKestrelServices(builder.Services, _parentServices);
        }

        var app = builder.Build();

        app.UseCors();

        // Angular 19 ng build places output under a browser/ subdirectory. Resolve it relative to this
        // assembly's own location (the plugin folder) rather than the app base dir, so the web UI ships
        // self-contained inside the plugin and is gone if the plugin DLL is omitted.
        // In a single-file publish Assembly.Location returns "" (not null), so GetDirectoryName("")
        // yields "" and a plain ?? fallback never fires — guard on IsNullOrEmpty, not null.
        var assemblyDir = Path.GetDirectoryName(typeof(RemoteWebService).Assembly.Location);
        var pluginDir = string.IsNullOrEmpty(assemblyDir) ? AppContext.BaseDirectory : assemblyDir;
        var wwwrootPath = Path.Combine(pluginDir, "wwwroot", "browser");
        if (Directory.Exists(wwwrootPath))
        {
            var fileProvider = new PhysicalFileProvider(wwwrootPath);
            app.UseDefaultFiles(new DefaultFilesOptions
            {
                FileProvider = fileProvider
            });
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = fileProvider
            });
        }

        var audioService = _parentServices.GetRequiredService<IAudioPlayService>();
        var messageBus = _parentServices.GetRequiredService<IMemoryMessageBus>();
        var trackStores = _parentServices.GetServices<ITrackStore>().ToList();
        var searchProviders = _parentServices.GetServices<IRemoteSearchProvider>().ToList();

        MapPlaybackEndpoints(app, audioService, messageBus, trackStores);
        MapVolumeEndpoints(app, audioService, messageBus);
        MapSearchEndpoints(app, searchProviders);
        MapArtworkEndpoint(app, trackStores);
        MapThemeEndpoint(app, _parentServices.GetRequiredService<IAccentColourResolver>());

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
        _logger.LogInformation("Remote Web listening on port {Port}", port);
        PublishCurrentState();
    }

    private void PublishCurrentState()
    {
        _parentServices.GetRequiredService<IMemoryMessageBus>()
            .Publish(new RemoteWebStateChangedEvent(_webApp is not null, _settings.Port));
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

    // The Map*Endpoints methods register routes that delegate to RemoteWebHandlers, where the actual
    // request logic lives (unit-tested without Kestrel). Parameter binding stays on the lambdas.
    private static void MapPlaybackEndpoints(
        WebApplication app,
        IAudioPlayService audioService,
        IMemoryMessageBus messageBus,
        List<ITrackStore> trackStores)
    {
        app.MapGet("/api/playback/state", () => RemoteWebHandlers.GetPlaybackState(audioService));
        app.MapGet("/api/playback/collection", () => RemoteWebHandlers.GetPlaybackCollection(audioService));
        app.MapPost("/api/playback/play", () => RemoteWebHandlers.Play(audioService));
        app.MapPost("/api/playback/pause", () => RemoteWebHandlers.Pause(audioService));
        app.MapPost("/api/playback/next", () => RemoteWebHandlers.Next(audioService));
        app.MapPost("/api/playback/previous", () => RemoteWebHandlers.Previous(audioService));
        app.MapPost("/api/playback/seek", (SeekRequest body) => RemoteWebHandlers.Seek(audioService, body.Position));
        app.MapPost("/api/playback/play/collection/{id}",
            (string id) => RemoteWebHandlers.PlayCollection(id, audioService, messageBus, trackStores));
        app.MapPost("/api/playback/play/collection/{id}/track/{trackId}",
            (string id, string trackId) =>
                RemoteWebHandlers.PlayCollectionTrack(id, trackId, messageBus, trackStores));
        app.MapPost("/api/browse/collection/{id}",
            (string id) => RemoteWebHandlers.BrowseCollection(id, messageBus, trackStores));
    }

    private static void MapArtworkEndpoint(WebApplication app, List<ITrackStore> trackStores)
    {
        app.MapGet("/api/artwork/{collectionId}",
            (string collectionId) => RemoteWebHandlers.GetArtwork(collectionId, trackStores));
    }

    private static void MapThemeEndpoint(WebApplication app, IAccentColourResolver accentResolver)
    {
        app.MapGet("/api/theme", () => RemoteWebHandlers.GetTheme(accentResolver));
    }

    private static void MapVolumeEndpoints(
        WebApplication app,
        IAudioPlayService audioService,
        IMemoryMessageBus messageBus)
    {
        app.MapGet("/api/playback/volume", () => RemoteWebHandlers.GetVolume(audioService));
        // The SseEventRelay subscribes to VolumeChangedEvent and broadcasts volume-changed,
        // so publishing on the bus is the single path that reaches connected clients.
        app.MapPost("/api/playback/volume",
            (SetVolumeRequest body) => RemoteWebHandlers.SetVolume(audioService, messageBus, body.Volume));
        app.MapPost("/api/playback/mute",
            (SetMuteRequest body) => RemoteWebHandlers.SetMute(audioService, messageBus, body.Muted));
    }

    private static void MapSearchEndpoints(
        WebApplication app,
        List<IRemoteSearchProvider> searchProviders)
    {
        app.MapGet("/api/search",
            (string q, string? types, CancellationToken ct) =>
                RemoteWebHandlers.Search(q, types, searchProviders, ct));
    }
}