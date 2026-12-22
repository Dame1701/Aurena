// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Playback;
using Aurena.Core.Streaming;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Subsonic.Plugin.Events;

namespace Subsonic.Plugin;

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

        messageBus.SubscribeAsync<SubsonicServerSettingsChangedEvent>(OnSettingsChangedAsync);
        messageBus.Subscribe<SubsonicServerStateRequestedEvent>(_ => PublishCurrentState());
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
            ApiKey = e.ApiKey,
            StreamingProfileId = e.StreamingProfileId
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
            // Not FriendlyError: the overwhelmingly common cause is the port, and a type-led sentence
            // ("the file could not be read") would be actively misleading about a failure to bind.
            _messageBus.Publish(new SubsonicServerStateChangedEvent(SubsonicServerState.Failed,
                $"The server could not start — check that port {_settings.Port} is free."));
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
        var builder = WebApplication.CreateSlimBuilder(new[]
        {
            $"--urls=http://0.0.0.0:{port}"
        });

        // Suppress ASP.NET Core's own logging to avoid noise in Aurena's log output.
        builder.Logging.ClearProviders();

        // Bridge the plugin singletons from the main app container into the web app's container, plus the
        // settings snapshot this server was built with — handlers and auth resolve all of these per request.
        // Every loaded library plugin (album, retro, …) is bridged and presented to the endpoints as one
        // aggregate library; with a single source this is a pass-through.
        builder.Services.AddSingleton(
            new AggregateLibrarySource(_serviceProvider.GetServices<ILibrarySource>().ToList()));
        builder.Services.AddSingleton(_serviceProvider.GetRequiredService<IPlaylistSource>());
        builder.Services.AddSingleton(_serviceProvider.GetRequiredService<IRatingService>());
        builder.Services.AddSingleton(_serviceProvider.GetRequiredService<IRemotePlayQueueStore>());
        builder.Services.AddSingleton(_settings);

        // Optional: only present when the audio-transformation plugin is loaded. Absent ⇒ the stream endpoint
        // serves the original file (no transcoding), keeping the server correct without that plugin.
        if (_serviceProvider.GetService<IStreamTranscoder>() is { } transcoder)
        {
            builder.Services.AddSingleton(transcoder);

            // Only meaningful when there's a transcoder: caches completed transcodes so a repeat play is
            // served as a seekable file rather than re-encoded.
            builder.Services.AddSingleton<SubsonicTranscodeCache>();
        }

        // Optional: sources that can synthesise a tune GStreamer can't decode (retro) to PCM for the stream
        // path. Each loaded provider is bridged; absent ⇒ retro simply can't stream (served as-is instead).
        foreach (var provider in _serviceProvider.GetServices<IDecodableSourceProvider>())
        {
            builder.Services.AddSingleton(provider);
        }

        // The web app's own logging is cleared (above) to keep Kestrel/ASP.NET noise out of Aurena's log, so
        // resolve a real logger from the host factory for the endpoints that need to say what they did — e.g.
        // the stream endpoint reporting its transcode decision. Registering this one concrete ILogger<T> from
        // the host factory doesn't reintroduce framework noise (Kestrel logs under other categories, still
        // cleared).
        builder.Services.AddSingleton(
            _serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Subsonic.Stream"));

        var app = builder.Build();

        app.UseSubsonicLogging(_logger);
        app.UseSubsonicAuth();
        app.MapSubsonicEndpoints();

        return app;
    }
}