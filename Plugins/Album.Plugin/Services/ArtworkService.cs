// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Album.Plugin.Events;
using Album.Plugin.Repository;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Microsoft.Extensions.Logging;

namespace Album.Plugin.Services;

internal sealed class ArtworkService : IArtworkService
{
    private readonly AlbumRepository _albumRepository;
    private readonly Dictionary<string, string> _artworkPaths = [];

    private readonly HttpClient _httpClient;
    private readonly JsonSerializerOptions _jsonSerializerOptions;

    private readonly ILogger<ArtworkService> _logger;
    private readonly IMemoryMessageBus _messageBus;

    public ArtworkService(HttpClient httpClient,
        JsonSerializerOptions jsonSerializerOptions,
        AlbumRepository albumRepository,
        IMemoryMessageBus messageBus,
        ILogger<ArtworkService> logger)
    {
        _httpClient = httpClient;
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "Audora/1.0");

        _jsonSerializerOptions = jsonSerializerOptions;

        _logger = logger;
        _messageBus = messageBus;
        _messageBus.SubscribeAsync<AlbumArtworkRequestEvent>(AlbumArtworkRequest);

        _albumRepository = albumRepository;
    }

    public void AddArtworkPath(string albumDirectory, string albumArtworkPath)
    {
        _artworkPaths.Add(albumDirectory, albumArtworkPath);
    }

    public async Task RetrieveAllArtwork(CancellationToken cancellationToken = default)
    {
        // This will retrieve any artwork we don't have from ITunes eventually
        await foreach (var album in _albumRepository.GetAllAlbumsAsyncEnumerable()
                           .WithCancellation(cancellationToken))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (_artworkPaths.TryGetValue(album.DirectoryPath, out var path))
            {
                album.ArtworkPath = path;
                await _albumRepository.AddOrUpdateAsync(album);
            }
            else
            {
                // This is a hack - make a proper event or have a general info event
                _messageBus.Publish(
                    new MediaEngineFileScannedEvent($"Getting artwork for: {album.Artist}, {album.Name}"));

                if (await GetArtwork(album, cancellationToken))
                {
                    album.ArtworkPath = FileTypes.CreateArtworkFilename(ResolveAbsoluteDir(album));
                    await _albumRepository.AddOrUpdateAsync(album);

                    _messageBus.Publish(new AlbumUpdatedEvent(album));
                }
            }
        }

        _messageBus.Publish(new MediaEngineFileScannedEvent(null));
    }

    public async Task<bool> GetArtwork(Models.Album album, CancellationToken cancellationToken = default)
    {
        var outputFilename = FileTypes.CreateArtworkFilename(ResolveAbsoluteDir(album));

        if (await GetArtworkFromITunes(album.Name, album.Artist, outputFilename, cancellationToken)
            || await GetArtworkFromMusicBrainz(album.Name, album.Artist, outputFilename, cancellationToken)
            || await GetArtworkFromDeezer(album.Name, album.Artist, outputFilename, cancellationToken))
            return true;

        // If the tag name didn't find anything, retry using the folder name — it's
        // often cleaner (no "Deluxe Edition", subtitles, etc.) and may match better.
        var folderName = Path.GetFileName(ResolveAbsoluteDir(album).TrimEnd(Path.DirectorySeparatorChar));
        if (string.Equals(folderName, album.Name, StringComparison.OrdinalIgnoreCase))
            return false;

        _logger.LogDebug("Retrying artwork for '{Album}' using folder name '{Folder}'", album.Name, folderName);

        return await GetArtworkFromITunes(folderName, album.Artist, outputFilename, cancellationToken)
               || await GetArtworkFromMusicBrainz(folderName, album.Artist, outputFilename, cancellationToken)
               || await GetArtworkFromDeezer(folderName, album.Artist, outputFilename, cancellationToken);
    }

    private async Task AlbumArtworkRequest(AlbumArtworkRequestEvent e)
    {
        var album = await _albumRepository.GetAlbumByIdAsync(e.Id);
        if (album is null)
        {
            return;
        }

        var path = !string.IsNullOrEmpty(album.ArtworkPath)
            ? album.ArtworkPath
            : FileTypes.CreateArtworkFilename(ResolveAbsoluteDir(album));

        if (File.Exists(path) && !e.ForceReplace)
        {
            album.ArtworkPath = path;
            await _albumRepository.AddOrUpdateAsync(album);

            _messageBus.Publish(new AlbumUpdatedEvent(album));
            return;
        }

        var result = await GetArtwork(album);
        if (result)
        {
            album.ArtworkPath = FileTypes.CreateArtworkFilename(ResolveAbsoluteDir(album));
            await _albumRepository.AddOrUpdateAsync(album);

            _messageBus.Publish(new AlbumUpdatedEvent(album));
        }
    }

    private static string ResolveAbsoluteDir(Models.Album album)
    {
        if (Path.IsPathRooted(album.DirectoryPath) || album.MediaPool is null)
            return album.DirectoryPath;
        return Path.Combine(album.MediaPool.RootPath, album.DirectoryPath);
    }

    private async Task<bool> GetArtworkFromITunes(string albumName, string artist, string outputFilename,
        CancellationToken cancellationToken = default)
    {
        albumName = albumName.SanatiseName();
        var response = await _httpClient.GetAsync(ArtworkUrls.GetItunesUrl(albumName, 10), cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Failed to fetch artwork from iTunes for album '{Album}'", albumName);
            return false;
        }

        var jsonResponse = await response.Content.ReadAsStringAsync(cancellationToken);
        var searchResponse =
            JsonSerializer.Deserialize<AppleITunesSearchResponseDto>(jsonResponse, _jsonSerializerOptions);

        var results = searchResponse?.Results ?? [];
        var foundArtwork = results.FirstOrDefault(a =>
                               string.Equals(a.ArtistName, artist, StringComparison.OrdinalIgnoreCase))
                           ?? (results.Count == 1 ? results[0] : null);
        if (foundArtwork is null)
        {
            return false;
        }

        var imageData = await _httpClient.GetByteArrayAsync(foundArtwork.ArtworkUrl600, cancellationToken);
        await File.WriteAllBytesAsync(outputFilename, imageData, cancellationToken);

        // Brief delay to avoid hammering the iTunes API across a large library.
        await Task.Delay(500, cancellationToken);
        return true;
    }

    private async Task<bool> GetArtworkFromMusicBrainz(string albumName, string artist, string outputFilename,
        CancellationToken cancellationToken = default)
    {
        albumName = albumName.SanatiseName();
        artist = artist.SanatiseName();

        var response = await _httpClient.GetAsync(ArtworkUrls.GetMusicBrainzUrl(albumName, artist, 5), cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Failed to fetch release from MusicBrainz for album '{Album}'", albumName);
            return false;
        }

        var jsonResponse = await response.Content.ReadAsStringAsync(cancellationToken);
        var searchResponse = JsonSerializer.Deserialize<MusicBrainzSearchResponseDto>(jsonResponse, _jsonSerializerOptions);

        var releases = searchResponse?.Releases ?? [];
        var release = releases.FirstOrDefault(r =>
                          r.ArtistCredit.Any(ac =>
                              string.Equals(ac.Artist?.Name, artist, StringComparison.OrdinalIgnoreCase)))
                      ?? (releases.Count == 1 ? releases[0] : null);
        if (release is null)
        {
            return false;
        }

        // Cover Art Archive redirects to the actual image; allow redirects.
        var imageData = await _httpClient.GetByteArrayAsync(ArtworkUrls.GetCoverArtArchiveUrl(release.Id), cancellationToken);
        await File.WriteAllBytesAsync(outputFilename, imageData, cancellationToken);

        await Task.Delay(1100, cancellationToken); // MusicBrainz rate limit: 1 req/sec
        return true;
    }

    private async Task<bool> GetArtworkFromDeezer(string albumName, string artist, string outputFilename,
        CancellationToken cancellationToken = default)
    {
        albumName = albumName.SanatiseName();
        artist = artist.SanatiseName();

        var response = await _httpClient.GetAsync(ArtworkUrls.GetDeezerUrl(albumName, artist, 10), cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Failed to fetch album from Deezer for album '{Album}'", albumName);
            return false;
        }

        var jsonResponse = await response.Content.ReadAsStringAsync(cancellationToken);
        var searchResponse = JsonSerializer.Deserialize<DeezerSearchResponseDto>(jsonResponse, _jsonSerializerOptions);

        var data = searchResponse?.Data ?? [];
        var foundAlbum = data.FirstOrDefault(a =>
                             string.Equals(a.Artist?.Name, artist, StringComparison.OrdinalIgnoreCase))
                         ?? (data.Count == 1 ? data[0] : null);
        if (foundAlbum is null || string.IsNullOrEmpty(foundAlbum.CoverXl))
        {
            return false;
        }

        var imageData = await _httpClient.GetByteArrayAsync(foundAlbum.CoverXl, cancellationToken);
        await File.WriteAllBytesAsync(outputFilename, imageData, cancellationToken);

        await Task.Delay(500, cancellationToken);
        return true;
    }
}