// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RetroFormats.Plugin.Data.Repository;
using RetroFormats.Plugin.Scan;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroMediaLibrary : IHostedService
{
    private readonly ILogger<RetroMediaLibrary> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly Lock _scanLock = new();
    private readonly RetroScanService _scanService;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly RetroFormatsSettings _settings;
    private bool _isScanning;
    private CancellationTokenSource _scanCts = new();

    public RetroMediaLibrary(
        RetroScanService scanService,
        RetroFormatsSettings settings,
        IServiceScopeFactory serviceScopeFactory,
        IMemoryMessageBus messageBus,
        ILogger<RetroMediaLibrary> logger)
    {
        _scanService = scanService;
        _settings = settings;
        _serviceScopeFactory = serviceScopeFactory;
        _messageBus = messageBus;
        _logger = logger;

        _messageBus.Subscribe<MediaLibraryScanItemsEvent>(OnScanRequested).BindToApplicationLifetime();
        _messageBus.Subscribe<CancelLibraryScanEvent>(OnCancelRequested).BindToApplicationLifetime();
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        NostalgicPlayerBootstrap.Initialize(_settings);

        using var scope = _serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<RetroContext>();
        await context.Database.MigrateAsync(cancellationToken);
        _messageBus.Publish(new RetroLibraryLoadedEvent());
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _scanCts.Cancel();
        return Task.CompletedTask;
    }

    private void OnScanRequested(MediaLibraryScanItemsEvent e)
    {
        if (e.Id != MediaLibraryIds.RetroMediaLibraryId)
        {
            return;
        }

        CancellationToken token;
        lock (_scanLock)
        {
            if (_isScanning)
            {
                return;
            }

            _isScanning = true;
            _scanCts = new CancellationTokenSource();
            token = _scanCts.Token;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await _scanService.ScanAllPoolsAsync(null, token);
                _messageBus.Publish(new RetroLibraryLoadedEvent());
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Retro library scan failed");
            }
            finally
            {
                lock (_scanLock)
                {
                    _isScanning = false;
                }

                _messageBus.Publish(new RetroLibraryScanCompletedEvent(false));
            }
        }, token);
    }

    private void OnCancelRequested(CancelLibraryScanEvent e)
    {
        if (e.Id == MediaLibraryIds.RetroMediaLibraryId)
        {
            _scanCts.Cancel();
        }
    }
}