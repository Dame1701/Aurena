// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Text.Json;
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Events;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Metadata;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Services.RateLimiting;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Artwork;

internal sealed class ArtworkService : IArtworkService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<ArtworkService> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IRateLimiterRegistry _rateLimiters;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ISidecarService _sidecarService;

    public ArtworkService(HttpClient httpClient,
        IServiceScopeFactory scopeFactory,
        IMediaPoolService mediaPoolService,
        IMemoryMessageBus messageBus,
        ISidecarService sidecarService,
        IRateLimiterRegistry rateLimiters,
        ILogger<ArtworkService> logger)
    {
        _httpClient = httpClient;
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "Aurena/1.0");
        _logger = logger;
        _mediaPoolService = mediaPoolService;
        _messageBus = messageBus;
        _messageBus.SubscribeAsync<AlbumArtworkRequestEvent>(AlbumArtworkRequest);
        _rateLimiters = rateLimiters;
        _scopeFactory = scopeFactory;
        _sidecarService = sidecarService;
    }

    public async Task RetrieveAllArtwork(ImmutableArray<MediaPoolId> poolIds,
        IProgress<ArtworkScanProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();

        var poolMap = await BuildPoolMapAsync();

        // Empty (or default) means library-wide — the Album tab's manual sweep. A library scan passes the pools
        // it walked, so a partial scan only fetches art for those and never touches pools it never scanned.
        var poolFilter = poolIds.IsDefaultOrEmpty ? null : poolIds.ToHashSet();

        var allAlbums = await albumRepository.GetAllAlbumsAsync();
        var pending = allAlbums
            .Where(a => poolFilter is null || poolFilter.Contains(a.MediaPoolId))
            .Select(a => (album: a, poolRoot: ResolvePoolRootPath(a, poolMap)))
            .Where(x => x.poolRoot is not null
                        // Skip a stale album inside an excluded folder (a podcast download area), the same way the
                        // file scan does — a manual sweep runs without the scan that would otherwise prune it.
                        && !AlbumFolderExclusion.IsInExcludedFolder(x.poolRoot!, x.album.DirectoryPath)
                        && !File.Exists(FileTypes.GetArtworkStorePath(x.poolRoot!, x.album.Id)))
            // Grouped by pool so each pool's albums are contiguous — the sweep then announces one per-pool signal
            // as it crosses into each pool, which the Scan tab uses to breathe that pool's artwork toggle.
            .OrderBy(x => x.album.MediaPoolId.ToString(), StringComparer.Ordinal)
            .ToList();

        _logger.LogInformation("Starting artwork retrieval — {Count} albums need artwork", pending.Count);

        // Surface each successfully-illustrated album as an "Artwork" row in its pool's Scan-tab found list — the
        // artwork analogue of the scanner's New/Updated and the loudness pass's Analysed rows. Reuses the generic
        // found event (the hub routes it by pool and tags it), so the host still names no artwork concept.
        void AnnounceIllustrated(Models.Album a)
        {
            _messageBus.Publish(new MediaScanItemFoundEvent(
                MediaLibraryIds.AlbumMediaLibraryId, a.MediaPoolId, a.Name, a.Artist, a.DirectoryPath,
                MediaScanItemStatus.Illustrated));
        }

        var current = 0;
        MediaPoolId? activePool = null;
        foreach (var (album, poolRootPath) in pending)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            // Crossed into a new pool: pulse its artwork toggle for the duration of its albums (the post-scan
            // analogue of MediaScanPoolStartedEvent). Only pools with albums needing art are ever announced, so a
            // retro-only pool's toggle never breathes even though it carries one.
            if (album.MediaPoolId != activePool)
            {
                activePool = album.MediaPoolId;
                _messageBus.Publish(new PostScanStepPoolStartedEvent(ArtworkPostScanContributor.StepId, album.MediaPoolId));
            }

            progress?.Report(new ArtworkScanProgress(++current, pending.Count, album.Artist, album.Name));

            EnsureArtworkDirectory(poolRootPath!);
            var artworkPath = FileTypes.GetArtworkStorePath(poolRootPath!, album.Id);

            try
            {
                if (await GetArtworkCoreAsync(album, poolRootPath!, cancellationToken))
                {
                    PrepareForEvent(album, poolRootPath!);
                    _messageBus.Publish(new AlbumUpdatedEvent(Models.AlbumSnapshot.From(album)));
                    AnnounceIllustrated(album);
                    continue;
                }

                var folderJpg = FileTypes.CreateArtworkFilename(ResolveAbsoluteDir(album, poolRootPath!));
                if (File.Exists(folderJpg))
                {
                    File.Copy(folderJpg, artworkPath);
                    PrepareForEvent(album, poolRootPath!);
                    _messageBus.Publish(new AlbumUpdatedEvent(Models.AlbumSnapshot.From(album)));
                    AnnounceIllustrated(album);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve artwork for '{Album}' by '{Artist}'",
                    album.Name, album.Artist);
            }
        }
    }

    public async Task<bool> GetArtwork(Models.Album album, CancellationToken cancellationToken = default)
    {
        var poolMap = await BuildPoolMapAsync();
        var poolRootPath = ResolvePoolRootPath(album, poolMap);
        if (poolRootPath is null)
        {
            return false;
        }

        EnsureArtworkDirectory(poolRootPath);
        if (!await GetArtworkCoreAsync(album, poolRootPath, cancellationToken))
        {
            return false;
        }

        PrepareForEvent(album, poolRootPath);
        _messageBus.Publish(new AlbumUpdatedEvent(Models.AlbumSnapshot.From(album)));
        return true;
    }

    private async Task<bool> GetArtworkCoreAsync(Models.Album album, string poolRootPath,
        CancellationToken cancellationToken)
    {
        var outputFilename = FileTypes.GetArtworkStorePath(poolRootPath, album.Id);

        var albumDir = ResolveAbsoluteDir(album, poolRootPath);
        var albumSidecar = await _sidecarService.ReadAlbumAsync(albumDir);
        var mbReleaseId = albumSidecar?.MbReleaseId is { Length: > 0 } id ? id : null;
        if (mbReleaseId is not null &&
            await GetArtworkFromCaaReleaseAsync(mbReleaseId, outputFilename, cancellationToken))
        {
            return true;
        }

        if (!string.IsNullOrEmpty(album.MbReleaseGroupId) &&
            await GetArtworkFromCaaReleaseGroupAsync(album.MbReleaseGroupId, outputFilename, cancellationToken))
        {
            return true;
        }

        var albumCandidates = BuildNameVariants(album.Name);
        var folderName = Path.GetFileName(ResolveAbsoluteDir(album, poolRootPath).TrimEnd(Path.DirectorySeparatorChar));
        if (!string.Equals(folderName, album.Name, StringComparison.OrdinalIgnoreCase))
        {
            albumCandidates.AddRange(BuildNameVariants(folderName));
        }

        var artistCandidates = BuildNameVariants(album.Artist);

        foreach (var albumVariant in albumCandidates)
        {
            foreach (var artistVariant in artistCandidates)
            {
                if (await TryAllServicesAsync(albumVariant, artistVariant, outputFilename, cancellationToken))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private async Task<bool> GetArtworkFromCaaReleaseAsync(
        string mbReleaseId, string outputFilename, CancellationToken cancellationToken)
    {
        try
        {
            var imageData = await _rateLimiters.Get(WellKnownRateLimits.CoverArtArchive.Key)
                .ExecuteAsync(ct => _httpClient.GetByteArrayAsync(
                    ArtworkUrls.GetCoverArtArchiveUrl(mbReleaseId), ct), cancellationToken);
            await File.WriteAllBytesAsync(outputFilename, imageData, cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "CAA release fetch failed for '{Id}'", mbReleaseId);
            return false;
        }
    }

    private async Task<bool> GetArtworkFromCaaReleaseGroupAsync(
        string mbReleaseGroupId, string outputFilename, CancellationToken cancellationToken)
    {
        try
        {
            var imageData = await _rateLimiters.Get(WellKnownRateLimits.CoverArtArchive.Key)
                .ExecuteAsync(ct => _httpClient.GetByteArrayAsync(
                    ArtworkUrls.GetCoverArtArchiveByReleaseGroupUrl(mbReleaseGroupId), ct), cancellationToken);
            await File.WriteAllBytesAsync(outputFilename, imageData, cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "CAA release-group fetch failed for '{Id}'", mbReleaseGroupId);
            return false;
        }
    }

    private async Task AlbumArtworkRequest(AlbumArtworkRequestEvent e)
    {
        using var scope = _scopeFactory.CreateScope();
        var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();

        var album = await albumRepository.GetAlbumByIdAsync(e.Id);
        if (album is null)
        {
            return;
        }

        var poolMap = await BuildPoolMapAsync();
        var poolRootPath = ResolvePoolRootPath(album, poolMap);
        if (poolRootPath is null)
        {
            return;
        }

        EnsureArtworkDirectory(poolRootPath);
        var artworkPath = FileTypes.GetArtworkStorePath(poolRootPath, album.Id);

        if (File.Exists(artworkPath) && !e.ForceReplace)
        {
            _messageBus.Publish(new AlbumUpdatedEvent(Models.AlbumSnapshot.From(album)));
            return;
        }

        if (await GetArtworkCoreAsync(album, poolRootPath, CancellationToken.None))
        {
            PrepareForEvent(album, poolRootPath);
            _messageBus.Publish(new AlbumUpdatedEvent(Models.AlbumSnapshot.From(album)));
        }
    }

    private async Task<Dictionary<MediaPoolId, string>> BuildPoolMapAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();
        return pools.ToDictionary(p => p.Id, p => p.RootPath);
    }

    private static string? ResolvePoolRootPath(Models.Album album, Dictionary<MediaPoolId, string> poolMap)
        => poolMap.TryGetValue(album.MediaPoolId, out var root) ? root : null;

    private static void PrepareForEvent(Models.Album album, string poolRootPath)
    {
        // Attach the pool reference for consumers; track FilePaths stay pool-relative.
        album.MediaPool = new MediaPool
        {
            RootPath = poolRootPath
        };
    }

    private static void EnsureArtworkDirectory(string poolRootPath)
    {
        Directory.CreateDirectory(Path.Combine(poolRootPath, FileTypes.ArtworkStoreName));
    }

    private static string ResolveAbsoluteDir(Models.Album album, string poolRootPath)
    {
        if (string.IsNullOrEmpty(album.DirectoryPath))
        {
            return poolRootPath;
        }

        return FileUtilities.ToAbsolutePath(poolRootPath, album.DirectoryPath);
    }

    private async Task<bool> TryAllServicesAsync(string albumName, string artist, string outputFilename,
        CancellationToken cancellationToken)
        => await GetArtworkFromITunes(albumName, artist, outputFilename, cancellationToken)
           || await GetArtworkFromMusicBrainz(albumName, artist, outputFilename, cancellationToken)
           || await GetArtworkFromDeezer(albumName, artist, outputFilename, cancellationToken);

    private static List<string> BuildNameVariants(string name)
    {
        var alternate = SwapAmpersand(name);
        return string.Equals(name, alternate, StringComparison.OrdinalIgnoreCase)
            ? [name]
            : [name, alternate];
    }

    private static string SwapAmpersand(string s)
        => s.Contains(" & ")
            ? s.Replace(" & ", " and ")
            : s.Replace(" and ", " & ", StringComparison.OrdinalIgnoreCase);

    private static bool NamesMatch(string? a, string b)
        => a is not null &&
           (string.Equals(a, b, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(SwapAmpersand(a), b, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(a, SwapAmpersand(b), StringComparison.OrdinalIgnoreCase));

    private async Task<bool> GetArtworkFromITunes(string albumName, string artist, string outputFilename,
        CancellationToken cancellationToken = default)
    {
        try
        {
            albumName = albumName.SanatiseName();
            var response = await _rateLimiters.Get(WellKnownRateLimits.ITunes.Key)
                .ExecuteAsync(ct => _httpClient.GetAsync(ArtworkUrls.GetItunesUrl(albumName, 10), ct),
                    cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("iTunes returned {Status} for album '{Album}'", response.StatusCode, albumName);
                return false;
            }

            var jsonResponse = await response.Content.ReadAsStringAsync(cancellationToken);
            var searchResponse =
                JsonSerializer.Deserialize(jsonResponse, AlbumJsonContext.Default.AppleITunesSearchResponseDto);

            var results = searchResponse?.Results ?? [];
            var foundArtwork = results.FirstOrDefault(a => NamesMatch(a.ArtistName, artist))
                               ?? (results.Count == 1 ? results[0] : null);
            if (foundArtwork is null || string.IsNullOrEmpty(foundArtwork.ArtworkUrl600))
            {
                return false;
            }

            var imageData = await _httpClient.GetByteArrayAsync(foundArtwork.ArtworkUrl600, cancellationToken);
            await File.WriteAllBytesAsync(outputFilename, imageData, cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "iTunes artwork fetch failed for album '{Album}'", albumName);
            return false;
        }
    }

    private async Task<bool> GetArtworkFromMusicBrainz(string albumName, string artist, string outputFilename,
        CancellationToken cancellationToken = default)
    {
        try
        {
            albumName = albumName.SanatiseName();
            artist = artist.SanatiseName();

            // Shares the "musicbrainz" limiter with the metadata client, so all callers respect the
            // single 1 req/sec budget MusicBrainz enforces per IP.
            var response = await _rateLimiters.Get(WellKnownRateLimits.MusicBrainz.Key)
                .ExecuteAsync(ct => _httpClient.GetAsync(
                    ArtworkUrls.GetMusicBrainzUrl(albumName, artist, 5), ct), cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("MusicBrainz returned {Status} for album '{Album}'", response.StatusCode,
                    albumName);
                return false;
            }

            var jsonResponse = await response.Content.ReadAsStringAsync(cancellationToken);
            var searchResponse =
                JsonSerializer.Deserialize(jsonResponse, AlbumJsonContext.Default.MusicBrainzSearchResponseDto);

            var releases = searchResponse?.Releases ?? [];
            var release = releases.FirstOrDefault(r =>
                              r.ArtistCredit.Any(ac => NamesMatch(ac.Artist?.Name, artist)))
                          ?? (releases.Count == 1 ? releases[0] : null);
            if (release is null)
            {
                return false;
            }

            var imageData = await _rateLimiters.Get(WellKnownRateLimits.CoverArtArchive.Key)
                .ExecuteAsync(ct => _httpClient.GetByteArrayAsync(
                    ArtworkUrls.GetCoverArtArchiveUrl(release.Id), ct), cancellationToken);
            await File.WriteAllBytesAsync(outputFilename, imageData, cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "MusicBrainz artwork fetch failed for album '{Album}'", albumName);
            return false;
        }
    }

    private async Task<bool> GetArtworkFromDeezer(string albumName, string artist, string outputFilename,
        CancellationToken cancellationToken = default)
    {
        try
        {
            albumName = albumName.SanatiseName();
            artist = artist.SanatiseName();

            var response = await _rateLimiters.Get(WellKnownRateLimits.Deezer.Key)
                .ExecuteAsync(ct => _httpClient.GetAsync(
                    ArtworkUrls.GetDeezerUrl(albumName, artist, 10), ct), cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Deezer returned {Status} for album '{Album}'", response.StatusCode, albumName);
                return false;
            }

            var jsonResponse = await response.Content.ReadAsStringAsync(cancellationToken);
            var searchResponse =
                JsonSerializer.Deserialize(jsonResponse, AlbumJsonContext.Default.DeezerSearchResponseDto);

            var data = searchResponse?.Data ?? [];
            var foundAlbum = data.FirstOrDefault(a => NamesMatch(a.Artist?.Name, artist))
                             ?? (data.Count == 1 ? data[0] : null);
            if (foundAlbum is null || string.IsNullOrEmpty(foundAlbum.CoverXl))
            {
                return false;
            }

            var imageData = await _httpClient.GetByteArrayAsync(foundAlbum.CoverXl, cancellationToken);
            await File.WriteAllBytesAsync(outputFilename, imageData, cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Deezer artwork fetch failed for album '{Album}'", albumName);
            return false;
        }
    }
}