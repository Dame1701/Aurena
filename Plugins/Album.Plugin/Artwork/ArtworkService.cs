// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Album.Plugin.Albums;
using Album.Plugin.Data.Repository;
using Album.Plugin.Metadata;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.UI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Artwork;

internal sealed class ArtworkService : IArtworkService
{
    private readonly HttpClient _httpClient;
    private readonly JsonSerializerOptions _jsonSerializerOptions;
    private readonly ILogger<ArtworkService> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly SidecarService _sidecarService;

    public ArtworkService(HttpClient httpClient,
        JsonSerializerOptions jsonSerializerOptions,
        IServiceScopeFactory scopeFactory,
        IMediaPoolService mediaPoolService,
        IMemoryMessageBus messageBus,
        SidecarService sidecarService,
        ILogger<ArtworkService> logger)
    {
        _httpClient = httpClient;
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "Audora/1.0");
        _jsonSerializerOptions = jsonSerializerOptions;
        _logger = logger;
        _mediaPoolService = mediaPoolService;
        _messageBus = messageBus;
        _messageBus.SubscribeAsync<AlbumArtworkRequestEvent>(AlbumArtworkRequest).BindToApplicationLifetime();
        _scopeFactory = scopeFactory;
        _sidecarService = sidecarService;
    }

    public async Task RetrieveAllArtwork(IProgress<ArtworkScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var albumRepository = scope.ServiceProvider.GetRequiredService<AlbumRepository>();

        var poolMap = await BuildPoolMapAsync();

        var allAlbums = await albumRepository.GetAllAlbumsAsync();
        var pending = allAlbums
            .Select(a => (album: a, poolRoot: ResolvePoolRootPath(a, poolMap)))
            .Where(x => x.poolRoot is not null &&
                        !File.Exists(FileTypes.GetArtworkStorePath(x.poolRoot!, x.album.Id)))
            .ToList();

        _logger.LogInformation("Starting artwork retrieval — {Count} albums need artwork", pending.Count);

        var current = 0;
        foreach (var (album, poolRootPath) in pending)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            progress?.Report(new ArtworkScanProgress(++current, pending.Count, album.Artist, album.Name));

            EnsureArtworkDirectory(poolRootPath!);
            var artworkPath = FileTypes.GetArtworkStorePath(poolRootPath!, album.Id);

            try
            {
                if (await GetArtworkCoreAsync(album, poolRootPath!, cancellationToken))
                {
                    PrepareForEvent(album, poolRootPath!);
                    _messageBus.Publish(new AlbumUpdatedEvent(album));
                    continue;
                }

                var folderJpg = FileTypes.CreateArtworkFilename(ResolveAbsoluteDir(album, poolRootPath!));
                if (File.Exists(folderJpg))
                {
                    File.Copy(folderJpg, artworkPath);
                    PrepareForEvent(album, poolRootPath!);
                    _messageBus.Publish(new AlbumUpdatedEvent(album));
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
        _messageBus.Publish(new AlbumUpdatedEvent(album));
        return true;
    }

    private async Task<bool> GetArtworkCoreAsync(Models.Album album, string poolRootPath,
        CancellationToken cancellationToken)
    {
        var outputFilename = FileTypes.GetArtworkStorePath(poolRootPath, album.Id);

        var mbReleaseId = await VoteMbReleaseIdFromSidecarsAsync(album, poolRootPath, _sidecarService);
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

    private static async Task<string?> VoteMbReleaseIdFromSidecarsAsync(Models.Album album, string poolRootPath, SidecarService sidecarService)
    {
        var votes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var track in album.Tracks)
        {
            var absolutePath = Path.IsPathRooted(track.FilePath)
                ? track.FilePath
                : Path.Combine(poolRootPath, track.FilePath);

            var sidecar = await sidecarService.ReadAsync(absolutePath);
            if (sidecar?.ReleaseCandidates is null)
            {
                continue;
            }

            foreach (var candidate in sidecar.ReleaseCandidates)
            {
                if (string.IsNullOrEmpty(candidate.MbReleaseId))
                {
                    continue;
                }

                votes.TryGetValue(candidate.MbReleaseId, out var count);
                votes[candidate.MbReleaseId] = count + 1;
            }
        }

        return votes.Count > 0 ? votes.MaxBy(kv => kv.Value).Key : null;
    }

    private async Task<bool> GetArtworkFromCaaReleaseAsync(
        string mbReleaseId, string outputFilename, CancellationToken cancellationToken)
    {
        try
        {
            var imageData = await _httpClient.GetByteArrayAsync(
                ArtworkUrls.GetCoverArtArchiveUrl(mbReleaseId), cancellationToken);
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
            var imageData = await _httpClient.GetByteArrayAsync(
                ArtworkUrls.GetCoverArtArchiveByReleaseGroupUrl(mbReleaseGroupId), cancellationToken);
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
        var albumRepository = scope.ServiceProvider.GetRequiredService<AlbumRepository>();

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
            _messageBus.Publish(new AlbumUpdatedEvent(album));
            return;
        }

        if (await GetArtworkCoreAsync(album, poolRootPath, CancellationToken.None))
        {
            PrepareForEvent(album, poolRootPath);
            _messageBus.Publish(new AlbumUpdatedEvent(album));
        }
    }

    private async Task<Dictionary<Guid, string>> BuildPoolMapAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();
        return pools.ToDictionary(p => p.Id, p => p.RootPath);
    }

    private static string? ResolvePoolRootPath(Models.Album album, Dictionary<Guid, string> poolMap)
    {
        var poolId = album.MediaPoolId;
        return poolId.HasValue && poolMap.TryGetValue(poolId.Value, out var root) ? root : null;
    }

    private static void PrepareForEvent(Models.Album album, string poolRootPath)
    {
        album.MediaPool = new MediaPool { RootPath = poolRootPath };
        foreach (var track in album.Tracks.Where(t => !Path.IsPathRooted(t.FilePath)))
        {
            track.FilePath = Path.Combine(poolRootPath, track.FilePath);
        }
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

        if (Path.IsPathRooted(album.DirectoryPath))
        {
            return album.DirectoryPath;
        }

        return Path.Combine(poolRootPath, album.DirectoryPath);
    }

    private async Task<bool> TryAllServicesAsync(string albumName, string artist, string outputFilename,
        CancellationToken cancellationToken)
    {
        return await GetArtworkFromITunes(albumName, artist, outputFilename, cancellationToken)
               || await GetArtworkFromMusicBrainz(albumName, artist, outputFilename, cancellationToken)
               || await GetArtworkFromDeezer(albumName, artist, outputFilename, cancellationToken);
    }

    private static List<string> BuildNameVariants(string name)
    {
        var alternate = SwapAmpersand(name);
        return string.Equals(name, alternate, StringComparison.OrdinalIgnoreCase)
            ? [name]
            : [name, alternate];
    }

    private static string SwapAmpersand(string s)
    {
        return s.Contains(" & ")
            ? s.Replace(" & ", " and ")
            : s.Replace(" and ", " & ", StringComparison.OrdinalIgnoreCase);
    }

    private static bool NamesMatch(string? a, string b)
    {
        return a is not null &&
               (string.Equals(a, b, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(SwapAmpersand(a), b, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, SwapAmpersand(b), StringComparison.OrdinalIgnoreCase));
    }

    private async Task<bool> GetArtworkFromITunes(string albumName, string artist, string outputFilename,
        CancellationToken cancellationToken = default)
    {
        try
        {
            albumName = albumName.SanatiseName();
            var response = await _httpClient.GetAsync(ArtworkUrls.GetItunesUrl(albumName, 10), cancellationToken);
            await Task.Delay(500, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("iTunes returned {Status} for album '{Album}'", response.StatusCode, albumName);
                return false;
            }

            var jsonResponse = await response.Content.ReadAsStringAsync(cancellationToken);
            var searchResponse =
                JsonSerializer.Deserialize<AppleITunesSearchResponseDto>(jsonResponse, _jsonSerializerOptions);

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

            var response =
                await _httpClient.GetAsync(ArtworkUrls.GetMusicBrainzUrl(albumName, artist, 5), cancellationToken);
            // MusicBrainz enforces 1 req/sec on their search API — delay after every call, hit or miss.
            await Task.Delay(1100, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("MusicBrainz returned {Status} for album '{Album}'", response.StatusCode,
                    albumName);
                return false;
            }

            var jsonResponse = await response.Content.ReadAsStringAsync(cancellationToken);
            var searchResponse =
                JsonSerializer.Deserialize<MusicBrainzSearchResponseDto>(jsonResponse, _jsonSerializerOptions);

            var releases = searchResponse?.Releases ?? [];
            var release = releases.FirstOrDefault(r =>
                              r.ArtistCredit.Any(ac => NamesMatch(ac.Artist?.Name, artist)))
                          ?? (releases.Count == 1 ? releases[0] : null);
            if (release is null)
            {
                return false;
            }

            var imageData =
                await _httpClient.GetByteArrayAsync(ArtworkUrls.GetCoverArtArchiveUrl(release.Id), cancellationToken);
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

            var response =
                await _httpClient.GetAsync(ArtworkUrls.GetDeezerUrl(albumName, artist, 10), cancellationToken);
            await Task.Delay(500, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Deezer returned {Status} for album '{Album}'", response.StatusCode, albumName);
                return false;
            }

            var jsonResponse = await response.Content.ReadAsStringAsync(cancellationToken);
            var searchResponse =
                JsonSerializer.Deserialize<DeezerSearchResponseDto>(jsonResponse, _jsonSerializerOptions);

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