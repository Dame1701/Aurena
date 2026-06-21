// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Aurena.Appliance;
using Aurena.Audio;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Aurena.Playlists;
using Aurena.Plugins;
using Aurena.UI.Extensions;
using Avalonia.Controls.Templates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Extensions.Logging;

namespace Aurena;

// The splash/window side of startup, behind an interface so the orchestrator below stays free of
// Avalonia and the UI thread and can be driven from a unit test with a recording fake.
internal interface IStartupView
{
    // Push a progress line to the splash. Implementations marshal to the UI thread.
    void ReportStatus(string status);

    // Resolve the main-window view model, activate UI-thread audio services, then create, show and
    // reveal the main window (fading the splash out). Runs on the UI thread inside the implementation.
    Task ShowMainWindowAsync(IServiceProvider services);
}

// Owns the order-dependent startup sequence that runs after the synchronous pre-DI bootstrap
// (config, logger handoff, theme, splash) has completed: scan plugins, build the provider, start the
// hosted services, construct the media engine, then hand off to the view to reveal the main window.
// Runs entirely off the UI thread; everything UI goes through IStartupView.
internal sealed class StartupOrchestrator
{
    private readonly ServiceCollection _services;
    private readonly DataTemplates _dataTemplates;
    private readonly string _pluginsPath;
    private readonly bool _kioskMode;
    private readonly IStartupView _view;

    public StartupOrchestrator(
        ServiceCollection services,
        DataTemplates dataTemplates,
        string pluginsPath,
        bool kioskMode,
        IStartupView view)
    {
        _services = services;
        _dataTemplates = dataTemplates;
        _pluginsPath = pluginsPath;
        _kioskMode = kioskMode;
        _view = view;
    }

    public async Task<IServiceProvider> RunAsync()
    {
        using var pluginLoggerFactory = new SerilogLoggerFactory(Log.Logger);
        var pluginLogger = pluginLoggerFactory.CreateLogger("PluginManager");

        Log.Logger.Debug("Scanning plugins from '{Path}'", _pluginsPath);

        _dataTemplates.RegisterPlaylistTemplates();
        _dataTemplates.RegisterTemplate(typeof(Hosts.Scan.ScanHubViewModel), typeof(Hosts.Scan.ScanHubView));

        await PluginManager.ScanAndRegister(
            _pluginsPath,
            status =>
            {
                _view.ReportStatus(status);
                return Task.CompletedTask;
            },
            _services,
            _dataTemplates,
            pluginLogger);

        _view.ReportStatus("Initialising services...");

        Log.Logger.Debug("Building service provider");
        var services = _services.BuildServiceProvider();

        // Show search-index build progress on the splash. The index is built inside a hosted
        // service's StartAsync (below), which is awaited, so the splash stays up until indexing
        // finishes. Subscribe before starting hosted services so the first progress events aren't
        // missed; the bus holds the handler strongly for the life of the subscription (the
        // container's lifetime), so a local is enough.
        Action<LibraryIndexingProgressEvent> indexingProgressHandler = progress =>
        {
            if (progress.Total == 0)
            {
                _view.ReportStatus("Preparing search index...");
            }
            else
            {
                var percent = progress.Current * 100 / progress.Total;
                _view.ReportStatus(
                    $"Indexing library {percent}% ({progress.Current:N0} of {progress.Total:N0})");
            }
        };
        services.GetRequiredService<IMemoryMessageBus>().Subscribe(indexingProgressHandler);

        var hostedServices = services.GetServices<IHostedService>().ToList();

        Log.Logger.Debug("Starting {Count} hosted services", hostedServices.Count);

        foreach (var hostedService in hostedServices)
        {
            var serviceName = hostedService.GetType().Name;
            Log.Logger.Debug("Starting hosted service: {Name}", serviceName);
            try
            {
                _view.ReportStatus($"Starting {ToDisplayName(serviceName)}...");
                await hostedService.StartAsync(CancellationToken.None);
                Log.Logger.Debug("Hosted service started: {Name}", serviceName);
            }
            catch (Exception ex)
            {
                Log.Logger.Error(ex, "Hosted service failed to start: {Name}", serviceName);

                // A critical service (e.g. schema migration) leaves the app unable to run correctly, so its
                // failure aborts startup. Optional plugin work is logged above and skipped — the app carries
                // on in a degraded state rather than refusing to open.
                if (hostedService is ICriticalStartupService)
                {
                    throw;
                }
            }
        }

        Log.Logger.Debug("All hosted services started");

        _view.ReportStatus("Starting media engine...");

        // Eagerly construct the media engine on this background thread so that any native
        // initialisation failure (e.g. GStreamer not installed) is caught by the caller's try/catch
        // here rather than crashing the UI thread silently.
        Log.Logger.Debug("Constructing media engine");
        _ = services.GetRequiredService<IMediaPlayerEngine>();
        Log.Logger.Debug("Media engine ready — opening main window");

        if (_kioskMode)
        {
            await SyncAudioOutputToBridgeAsync(services);
        }

        await _view.ShowMainWindowAsync(services);

        return services;
    }

    // Tell the PCM bridge which sink to target from boot. aurena-run has already set the default sink,
    // but the bridge has to be born routing there explicitly — pipewire won't default-route to an
    // unavailable (no-ELD) HDMI sink. Runs after the engine is constructed (so it's subscribed) and
    // kiosk-only.
    private static async Task SyncAudioOutputToBridgeAsync(IServiceProvider services)
    {
        try
        {
            var outputs = await services.GetRequiredService<IAudioOutputService>().GetOutputsAsync();
            if (outputs.FirstOrDefault(o => o.IsDefault) is { } active)
            {
                services.GetRequiredService<IMemoryMessageBus>().Publish(new AudioOutputDeviceChangedEvent(active.Id));
            }
        }
        catch (Exception ex)
        {
            Log.Logger.Warning(ex, "Failed to sync initial audio output to the bridge");
        }
    }

    private static string ToDisplayName(string typeName)
    {
        var name = typeName.Replace("Service", "").Replace("HostedService", "").Trim();
        var result = Regex.Replace(name, "([a-z])([A-Z])", "$1 $2");
        return result;
    }
}
