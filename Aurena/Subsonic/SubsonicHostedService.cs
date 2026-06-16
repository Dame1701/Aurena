// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Threading;
using System.Threading.Tasks;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Subsonic;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aurena.Subsonic;

// Lifecycle owner for the embedded Subsonic/OpenSubsonic server: starts and stops the Kestrel app in
// step with the configured Enabled flag, reacts to settings changes by rebuilding it, and reports state
// on the message bus. The protocol surface (auth, endpoints, mapping) lives in the sibling files this
// composes in BuildWebApp.
internal sealed class SubsonicHostedService : IHostedService
{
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

        // Bridge the plugin singletons from the main app container into the web app's container, plus the
        // settings snapshot this server was built with — handlers and auth resolve all of these per request.
        builder.Services.AddSingleton(_serviceProvider.GetRequiredService<ISubsonicLibraryService>());
        builder.Services.AddSingleton(_serviceProvider.GetRequiredService<ISubsonicPlaylistService>());
        builder.Services.AddSingleton(_serviceProvider.GetRequiredService<IRatingService>());
        builder.Services.AddSingleton(_settings);

        var app = builder.Build();

        app.UseSubsonicLogging(_logger);
        app.UseSubsonicAuth();
        app.MapSubsonicEndpoints();

        return app;
    }
}
