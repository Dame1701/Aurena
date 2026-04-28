// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Album.Plugin.Events;
using Album.Plugin.Repository;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Album.Plugin.Services;

internal sealed class ArtworkService : IArtworkService
{
    private readonly HttpClient _httpClient;
    private readonly JsonSerializerOptions _jsonSerializerOptions;
    private readonly ILogger<ArtworkService> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceScopeFactory _scopeFactory;

    public ArtworkService(HttpClient httpClient,
        JsonSerializerOptions jsonSerializerOptions,
        IServiceScopeFactory scopeFactory,
        IMemoryMessageBus messageBus,
        ILogger<ArtworkService> logger)
    {
        _httpClient = httpClient;
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "Audora/1.0");
        _jsonSerializerOptions = jsonSerializerOptions;
        _logger = logger;
        _messageBus = messageBus;
        _messageBus.SubscribeAsync<AlbumArtworkRequestEvent>(AlbumArtworkRequest).BindToApplicationLifetime();
        _scopeFactory = scopeFactory;
    }

    public async Task RetrieveAllArtwork(CancellationToken cancellationToken = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var albumRepository = scope.ServiceProvider.GetRequiredService<AlbumRepository>();

        _logger.LogInformation("Starting artwork retrieval");

        await foreach (var album in albumRepository.GetAllAlbumsAsyncEnumerable()
                           .WithCancellation(cancellationToken))
        {
            if (cancellationToken.IsCancellationRequested) break;

            if (album.MediaPool is null)
            {
                _logger.LogWarning("Skipping artwork for '{Album}' — no media pool", album.Name);
                continue;
            }

            var artworkPath = FileTypes.GetArtworkStorePath(album.MediaPool.RootPath, album.Id);
            if (File.Exists(artworkPath)) continue;

            EnsureArtworkDirectory(album.MediaPool.RootPath);

            _messageBus.Publish(
                new MediaEngineFileScannedEvent($"Getting artwork for: {album.Artist}, {album.Name}"));

            try
            {
                if (await GetArtwork(album, cancellationToken))
                {
                    _messageBus.Publish(new AlbumUpdatedEvent(album));
                    continue;
                }

                var folderJpg = FileTypes.CreateArtworkFilename(ResolveAbsoluteDir(album));
                if (File.Exists(folderJpg))
                {
                    File.Copy(folderJpg, artworkPath);
                    _messageBus.Publish(new AlbumUpdatedEvent(album));
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve artwork for '{Album}' by '{Artist}'",
                    album.Name, album.Artist);
            }
        }

        _messageBus.Publish(new MediaEngineFileScannedEvent(null));
    }

    public async Task<bool> GetArtwork(Models.Album album, CancellationToken cancellationToken = default)
    {
        if (album.MediaPool is null) return false;

        EnsureArtworkDirectory(album.MediaPool.RootPath);
        var outputFilename = FileTypes.GetArtworkStorePath(album.MediaPool.RootPath, album.Id);

        var albumCandidates = BuildNameVariants(album.Name);
        var folderName = Path.GetFileName(ResolveAbsoluteDir(album).TrimEnd(Path.DirectorySeparatorChar));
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

    private async Task AlbumArtworkRequest(AlbumArtworkRequestEvent e)
    {
        using var scope = _scopeFactory.CreateScope();
        var albumRepository = scope.ServiceProvider.GetRequiredService<AlbumRepository>();

        var album = await albumRepository.GetAlbumByIdAsync(e.Id);
        if (album is null || album.MediaPool is null) return;

        EnsureArtworkDirectory(album.MediaPool.RootPath);
        var artworkPath = FileTypes.GetArtworkStorePath(album.MediaPool.RootPath, album.Id);

        if (File.Exists(artworkPath) && !e.ForceReplace)
        {
            _messageBus.Publish(new AlbumUpdatedEvent(album));
            return;
        }

        if (await GetArtwork(album))
        {
            _messageBus.Publish(new AlbumUpdatedEvent(album));
        }
    }

    private static void EnsureArtworkDirectory(string poolRootPath)
        => Directory.CreateDirectory(Path.Combine(poolRootPath, FileTypes.ArtworkStoreName));

    private static string ResolveAbsoluteDir(Models.Album album)
    {
        if (Path.IsPathRooted(album.DirectoryPath) || album.MediaPool is null)
            return album.DirectoryPath;
        return Path.Combine(album.MediaPool.RootPath, album.DirectoryPath);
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
            if (foundArtwork is null || string.IsNullOrEmpty(foundArtwork.ArtworkUrl600)) return false;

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
            if (release is null) return false;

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
            if (foundAlbum is null || string.IsNullOrEmpty(foundAlbum.CoverXl)) return false;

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
