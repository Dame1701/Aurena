// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI;
using Material.Icons;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Tagger.Plugin.Services;
using Tagger.Plugin.Settings;

namespace Tagger.Plugin.Actions;

public class FingerprintLibraryAction(
    IServiceScopeFactory scopeFactory,
    TaggerSettings settings,
    ILogger<FingerprintLibraryAction> logger) : ILibraryScanAction
{
    public string Label => "Fingerprint Library";
    public string ToolTip => "Scan all media pools, fingerprint audio files and update tags from MusicBrainz";
    public MaterialIconKind Icon => MaterialIconKind.Fingerprint;

    public async Task ExecuteAsync(CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        var mediaPoolService = scope.ServiceProvider.GetRequiredService<IMediaPoolService>();
        var fingerprintService = scope.ServiceProvider.GetRequiredService<FingerprintService>();

        var pools = await mediaPoolService.GetAllAsync();

        foreach (var pool in pools)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            if (!Directory.Exists(pool.RootPath))
            {
                logger.LogWarning("Media pool root not found: '{Path}'", pool.RootPath);
                continue;
            }

            logger.LogInformation("Fingerprinting media pool '{Pool}' at '{Path}'", pool.Name, pool.RootPath);
            await ScanDirectoryAsync(fingerprintService, pool.RootPath, cancellationToken);
        }

        logger.LogInformation("Library fingerprinting complete");
    }

    private async Task ScanDirectoryAsync(
        FingerprintService service, string directory, CancellationToken cancellationToken)
    {
        var audioFiles = Directory.GetFiles(directory)
            .Where(IsSupportedAudioFile)
            .ToList();

        var semaphore = new SemaphoreSlim(settings.ScanParallelism);
        var tasks = audioFiles.Select(async filePath =>
        {
            await semaphore.WaitAsync(cancellationToken);
            try
            {
                await ProcessFileAsync(service, filePath, cancellationToken);
            }
            finally
            {
                semaphore.Release();
            }
        });

        await Task.WhenAll(tasks);

        foreach (var subdirectory in Directory.GetDirectories(directory))
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            await ScanDirectoryAsync(service, subdirectory, cancellationToken);
        }
    }

    private async Task ProcessFileAsync(
        FingerprintService service, string filePath, CancellationToken cancellationToken)
    {
        var fp = await service.GetFingerprintAsync(filePath, cancellationToken);
        if (fp is null)
            return;

        var candidates = await service.LookupAcoustIdAsync(fp.Value.Fingerprint, fp.Value.Duration, cancellationToken);
        if (candidates.Count == 0)
            return;

        var (mbId, score) = candidates[0];
        if (score < settings.MinimumConfidence)
        {
            logger.LogDebug("Low confidence {Score:P0} for '{File}' — skipping", score, filePath);
            return;
        }

        var recording = await service.LookupMusicBrainzAsync(mbId, score, cancellationToken);
        if (recording is null)
            return;

        await service.WriteTagsAsync(filePath, recording);
        logger.LogInformation("Tagged '{File}' → {Title} / {Artist}", filePath, recording.Title, recording.Artist);
    }

    private static bool IsSupportedAudioFile(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".mp3" or ".flac" or ".ogg" or ".m4a" or ".aac" or ".wav" or ".wma" or ".opus";
    }
}
