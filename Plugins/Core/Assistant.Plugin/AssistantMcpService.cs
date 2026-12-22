// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Assistant.Plugin.Diagnostics;
using Assistant.Plugin.Events;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.MessageBus;
using Aurena.Core.Remote;
using Aurena.Core.TrackIndex;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Assistant.Plugin;

// Hosts the MCP server inside the Aurena process on a loopback Kestrel endpoint. The LLM never speaks
// MCP directly: an MCP client (Inspector / Claude Code / the prompt app) connects here, discovers the
// tools, and calls them; each tool runs in-process against Aurena's live services — no IPC. This is a
// second Kestrel alongside RemoteWeb's on its own port, deliberately self-contained so the plugin stays
// removable and works even when Remote Web is disabled. Gated by the assistant's master switch: while
// disabled the server never binds, and toggling the switch starts/stops it live — mirrors RemoteWebService.
internal sealed class AssistantMcpService : IHostedService
{
    // Fixed loopback port for the MCP endpoint. Localhost only — this is a control surface for the
    // machine's own MCP client, not a LAN service like Remote Web.
    private const int Port = 3900;

    private readonly ILogger<AssistantMcpService> _logger;
    private readonly IServiceProvider _parentServices;
    private readonly AssistantSettings _settings;

    private WebApplication? _webApp;

    public AssistantMcpService(IServiceProvider parentServices, ILogger<AssistantMcpService> logger)
    {
        _parentServices = parentServices;
        _logger = logger;
        _settings = parentServices.GetRequiredService<AssistantSettings>();

        parentServices.GetRequiredService<IMemoryMessageBus>()
            .SubscribeAsync<AssistantSettingsChangedEvent>(OnSettingsChangedAsync);
    }

    public async Task StartAsync(CancellationToken ct)
    {
        if (!_settings.Enabled)
        {
            _logger.LogInformation("Assistant disabled — set Assistant.Plugin:Enabled=true to start");
            return;
        }

        await StartServerAsync(ct);
    }

    public async Task StopAsync(CancellationToken ct)
    {
        await StopServerAsync(ct);
    }

    // Toggling the master switch starts/stops the loopback server without an app restart. Only the enabled
    // flag governs the binding — the port is fixed and the Ollama endpoint/model are read fresh per turn — so
    // act solely on the on/off transition and ignore the section's other auto-saved edits, which now publish
    // their own events. The settings editor owns the writes to the shared AssistantSettings instance, so read
    // the flag off the event rather than mutating it here.
    private async Task OnSettingsChangedAsync(AssistantSettingsChangedEvent e)
    {
        var running = _webApp is not null;
        if (e.Enabled == running)
        {
            return;
        }

        if (e.Enabled)
        {
            await StartServerAsync(CancellationToken.None);
        }
        else
        {
            await StopServerAsync(CancellationToken.None);
        }
    }

    private async Task StartServerAsync(CancellationToken ct)
    {
        if (_webApp is not null)
        {
            return;
        }

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        // Keep the server quiet (no console spew alongside the app), but tap tool-invocation exceptions the
        // SDK would otherwise swallow behind "An error occurred" into the shared sink, so the agent loop can
        // report the real cause on the mini player's outcome line.
        builder.Logging.AddProvider(new ToolErrorCapturingLoggerProvider(
            _parentServices.GetRequiredService<ToolInvocationErrorSink>()));
        // ListenLocalhost binds BOTH 127.0.0.1 and [::1]: a loopback-only control surface, but on both
        // address families. Binding IPv4 alone (IPAddress.Loopback) breaks Node-based MCP clients — the
        // MCP Inspector's proxy resolves "localhost" to IPv6 ::1 first on macOS and gets connection refused.
        builder.Services.Configure<KestrelServerOptions>(options => options.ListenLocalhost(Port));

        // Tools resolve their Aurena dependencies from this container, so hand it the parent's live
        // singletons — the MCP server drives the exact same services the UI does; it is just another
        // client on the same command surface, never a private copy of anything. Playback commands go out
        // on the bus (PublishTrackChange), search fans out over every plugin's IRemoteSearchProvider, and
        // collections are resolved through the shared ITrackStore hydration path.
        builder.Services.AddSingleton(_parentServices.GetRequiredService<IAudioPlayService>());
        builder.Services.AddSingleton(_parentServices.GetRequiredService<IMemoryMessageBus>());
        foreach (var store in _parentServices.GetServices<ITrackStore>())
        {
            builder.Services.AddSingleton(store);
        }

        foreach (var provider in _parentServices.GetServices<IRemoteSearchProvider>())
        {
            builder.Services.AddSingleton(provider);
        }

        // Each plugin's track source, so the discovery tools can resolve loose facet-index keys to playable
        // tracks in one batched call per source — the same ResolveManyAsync path a playlist plays through.
        foreach (var source in _parentServices.GetServices<ITrackSource>())
        {
            builder.Services.AddSingleton(source);
        }

        // The kernel's track-facet read seam, so the discovery tools can browse/play by genre and artist —
        // the same reader the smart-playlist engine queries, shared from the parent container.
        builder.Services.AddSingleton(_parentServices.GetRequiredService<ITrackFacetReader>());

        // The shared settings singleton (the SAME instance the settings editor mutates), so a changed track
        // limit is seen live by the discovery tools without rebuilding this server.
        builder.Services.AddSingleton(_parentServices.GetRequiredService<AssistantSettings>());

        builder.Services
            .AddMcpServer()
            .WithHttpTransport()
            .WithTools<PlaybackTools>()
            .WithTools<LibraryTools>()
            .WithTools<DiscoveryTools>();

        var app = builder.Build();
        app.MapMcp();

        _webApp = app;
        await app.StartAsync(ct);
        _logger.LogInformation("Assistant MCP server listening on http://localhost:{Port}", Port);
    }

    private async Task StopServerAsync(CancellationToken ct)
    {
        if (_webApp is not null)
        {
            await _webApp.StopAsync(ct);
            await _webApp.DisposeAsync();
            _webApp = null;
        }
    }
}