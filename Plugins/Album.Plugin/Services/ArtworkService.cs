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
                    album.ArtworkPath = album.GenerateArtworkPath();
                    await _albumRepository.AddOrUpdateAsync(album);

                    _messageBus.Publish(new AlbumUpdatedEvent(album));
                }
            }
        }

        _messageBus.Publish(new MediaEngineFileScannedEvent(null));
    }

    public async Task<bool> GetArtwork(Models.Album album, CancellationToken cancellationToken = default)
    {
        return await GetArtworkFromITunes(album.Name, album.Artist, album.GenerateArtworkPath(), cancellationToken);
    }

    private async Task AlbumArtworkRequest(AlbumArtworkRequestEvent e)
    {
        var album = await _albumRepository.GetAlbumByIdAsync(e.Id);
        if (album is null)
        {
            return;
        }

        var path = album.ArtworkPath;
        if (string.IsNullOrEmpty(album.ArtworkPath))
        {
            path = album.GenerateArtworkPath();
        }

        if (!string.IsNullOrWhiteSpace(path))
        {
            if (File.Exists(path))
            {
                album.ArtworkPath = path;
                await _albumRepository.AddOrUpdateAsync(album);

                _messageBus.Publish(new AlbumUpdatedEvent(album));
                return;
            }
        }

        path = album.GenerateArtworkPath();
        var result = await GetArtworkFromITunes(
            album.Name,
            album.Artist,
            path);

        if (result)
        {
            album.ArtworkPath = path;
            await _albumRepository.AddOrUpdateAsync(album);

            _messageBus.Publish(new AlbumUpdatedEvent(album));
        }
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

        var foundArtwork = searchResponse?.Results.FirstOrDefault(a => a.ArtistName == artist);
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
}