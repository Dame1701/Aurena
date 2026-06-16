// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;
using RetroFormats.Plugin.Scan;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroMediaLibrary : IHostedService
{
    // Summaries stream into the grid in batches; each batch is one UI-thread post + one ItemsRepeater
    // update, so a tiny batch means thousands of posts at HVSC scale. Large enough to slash that churn.
    private const int BatchRetrieveCount = 200;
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

        _messageBus.SubscribeAsync<MediaLibraryRequestItemsEvent>(RequestItemsAsync).BindToApplicationLifetime();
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

    // Streams track-less grid summaries back to the library view in batches, in response to the host's
    // load request. The grid never holds a single RetroTrack — a collection's tracks are hydrated on
    // demand when it is opened.
    private async Task RequestItemsAsync(MediaLibraryRequestItemsEvent e)
    {
        if (e.Id != MediaLibraryIds.RetroMediaLibraryId)
        {
            return;
        }

        var batch = new List<RetroCollectionSummary>();
        var firstBatch = true;

        try
        {
            await foreach (var summary in _scanService.StreamCollectionSummariesAsync(
                               _settings.MinSubsongDurationSeconds))
            {
                batch.Add(summary);
                if (batch.Count >= BatchRetrieveCount)
                {
                    _messageBus.Publish(new RetroCollectionsAddedEvent(batch, firstBatch));
                    firstBatch = false;
                    batch = [];
                }
            }

            // Always publish the final batch — even when empty on the first pass — so an emptied
            // library resets the grid instead of leaving stale tiles behind.
            if (batch.Count > 0 || firstBatch)
            {
                _messageBus.Publish(new RetroCollectionsAddedEvent(batch, firstBatch));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to stream retro collection summaries");
        }
    }

    private void OnCancelRequested(CancelLibraryScanEvent e)
    {
        if (e.Id == MediaLibraryIds.RetroMediaLibraryId)
        {
            _scanCts.Cancel();
        }
    }
}