// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.UI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Tagger.Plugin.Services;
using Tagger.Plugin.Settings;

namespace Tagger.Plugin.Actions;

public class FingerprintAlbumAction(
    IServiceScopeFactory scopeFactory,
    TaggerSettings settings,
    ILogger<FingerprintAlbumAction> logger) : IAlbumContextAction
{
    public string Label => "Fingerprint & Tag Album";

    public bool CanExecute(AlbumContextInfo album) => !string.IsNullOrEmpty(settings.AcoustIdApiKey);

    public void Execute(AlbumContextInfo album)
    {
        _ = Task.Run(() => RunAsync(album));
    }

    private async Task RunAsync(AlbumContextInfo album)
    {
        using var scope = scopeFactory.CreateScope();
        var fingerprintService = scope.ServiceProvider.GetRequiredService<FingerprintService>();
        var mediaPoolService = scope.ServiceProvider.GetRequiredService<IMediaPoolService>();

        string albumPath;
        if (album.MediaPoolId.HasValue)
        {
            var pools = await mediaPoolService.GetAllAsync();
            var pool = pools.FirstOrDefault(p => p.Id == album.MediaPoolId.Value);
            albumPath = pool is not null
                ? Path.Combine(pool.RootPath, album.DirectoryPath)
                : album.DirectoryPath;
        }
        else
        {
            albumPath = album.DirectoryPath;
        }

        if (!Directory.Exists(albumPath))
        {
            logger.LogWarning("Album directory not found: '{Path}'", albumPath);
            return;
        }

        var audioFiles = Directory.GetFiles(albumPath)
            .Where(IsSupportedAudioFile)
            .ToList();

        logger.LogInformation("Fingerprinting {Count} files in '{Album}'", audioFiles.Count, album.Name);

        foreach (var filePath in audioFiles)
        {
            await ProcessFileAsync(fingerprintService, filePath);
        }

        logger.LogInformation("Finished fingerprinting album '{Album}'", album.Name);
    }

    private async Task ProcessFileAsync(FingerprintService service, string filePath)
    {
        var fp = await service.GetFingerprintAsync(filePath);
        if (fp is null)
            return;

        var candidates = await service.LookupAcoustIdAsync(fp.Value.Fingerprint, fp.Value.Duration);
        if (candidates.Count == 0)
            return;

        var (mbId, score) = candidates[0];
        if (score < settings.MinimumConfidence)
        {
            logger.LogDebug("Low confidence {Score:P0} for '{File}' — skipping", score, filePath);
            return;
        }

        var recording = await service.LookupMusicBrainzAsync(mbId, score);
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
