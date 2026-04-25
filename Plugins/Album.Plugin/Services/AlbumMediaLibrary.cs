// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using Album.Plugin.Events;
using Album.Plugin.Extensions;
using Album.Plugin.Repository;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using File = TagLib.File;
using TrackSearchResult = Album.Plugin.Events.TrackSearchResult;

namespace Album.Plugin.Services;

internal sealed class AlbumMediaLibrary : IHostedService
{
    private const int BatchRetrieveCount = 10;
    private readonly IArtworkService _artworkService;
    private readonly ILogger<AlbumMediaLibrary> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly Lock _scanLock = new();
    private readonly ISearchService _searchService;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private CancellationTokenSource _scanCts = new();
    private volatile ScannerState _state = ScannerState.Idle;

    public AlbumMediaLibrary(
        IServiceScopeFactory serviceScopeFactory,
        IMemoryMessageBus messageBus,
        IArtworkService artworkService,
        ISearchService searchService,
        ILogger<AlbumMediaLibrary> logger)
    {
        _logger = logger;
        _serviceScopeFactory = serviceScopeFactory;

        _messageBus = messageBus;
        _messageBus.SubscribeAsync<MediaLibraryRequestItemsEvent>(RequestItemsAsync).BindToApplicationLifetime();
        _messageBus.Subscribe<MediaLibraryScanItemsEvent>(ScanItems).BindToApplicationLifetime();
        _messageBus.Subscribe<MediaLibrarySearchItemsEvent>(SearchItems).BindToApplicationLifetime();

        _messageBus.Subscribe<RescanAlbumRequestEvent>(RescanAlbum).BindToApplicationLifetime();
        _messageBus.Subscribe<DeleteAlbumRequestEvent>(DeleteAlbum).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<AlbumRipCompletedEvent>(OnAlbumRipCompletedAsync).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<SaveTrackTagsRequestedEvent>(SaveTagsAsync).BindToApplicationLifetime();

        _artworkService = artworkService;
        _searchService = searchService;
    }

    public MediaLibraryId Id => MediaLibraryIds.AlbumMediaLibraryId;

    private ConcurrentDictionary<AlbumId, Models.Album> Albums { get; } = new();

    public ScannerState State
    {
        get => _state;
        set => _state = value;
    }

    public List<string> Errors { get; } = [];

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();
        await context.Database.MigrateAsync(cancellationToken);
        _messageBus.Publish(new MediaLibraryRequestItemsEvent(Id));
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _scanCts.Cancel();
        return Task.CompletedTask;
    }

    public Models.Album? GetAlbum(AlbumId id)
    {
        return Albums.TryGetValue(id, out var album) ? album : null;
    }

    public void Stop()
    {
        if (State == ScannerState.Stopping || State == ScannerState.Idle)
        {
            return;
        }

        State = ScannerState.Stopping;
        _scanCts.Cancel();
    }

    private void ScanItems(MediaLibraryScanItemsEvent e)
    {
        if (e.Id != Id)
        {
            return;
        }

        CancellationToken token;
        lock (_scanLock)
        {
            if (State != ScannerState.Idle)
            {
                return;
            }

            State = ScannerState.ScanningMusic;
            _scanCts = new CancellationTokenSource();
            token = _scanCts.Token;
        }

        Errors.Clear();

        Task.Run(async () =>
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var albumRepository = scope.ServiceProvider.GetRequiredService<AlbumRepository>();
            var mediaPoolRepository = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();

            var pools = await mediaPoolRepository.GetAllAsync();

            if (pools.Count == 0)
            {
                Errors.Add("No media pools configured. Add a media pool in the Media Pools editor.");
                State = ScannerState.Idle;
                return;
            }

            // Collect albums found during this scan so the search index is updated
            // only with new entries — avoids allocating a copy of the full Albums
            // dictionary and adding duplicate Lucene documents on rescan.
            var scannedAlbums = new List<Models.Album>();

            foreach (var pool in pools)
            {
                if (token.IsCancellationRequested)
                {
                    break;
                }

                if (!Directory.Exists(pool.RootPath))
                {
                    Errors.Add($"Media pool '{pool.Name}': directory not found at '{pool.RootPath}'");
                    continue;
                }

                await ScanDirectory(albumRepository, pool, pool.RootPath, scannedAlbums, token);
            }

            _messageBus.Publish(new MediaEngineFileScannedEvent(null));

            _searchService.AddAlbumsToSearchIndex(scannedAlbums);
            _searchService.AddTracksToSearchIndex(scannedAlbums.SelectMany(a => a.Tracks.Select(t => (t, a))));

            State = ScannerState.RetrievingArtwork;
            await _artworkService.RetrieveAllArtwork();

            State = ScannerState.Idle;
        }, token);
    }

    private async Task RequestItemsAsync(MediaLibraryRequestItemsEvent e)
    {
        if (e.Id != Id)
        {
            return;
        }

        State = ScannerState.LoadingAlbumsFromDb;

        var counter = 0;
        var retrievedBatch = new List<Models.Album>();

        try
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var albumRepository = scope.ServiceProvider.GetRequiredService<AlbumRepository>();
            var mediaPoolRepository = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();

            var pools = (await mediaPoolRepository.GetAllAsync())
                .ToDictionary(p => p.Id);

            await foreach (var album in albumRepository.GetAllAlbumsAsyncEnumerable())
            {
                ResolvePaths(album, pools);

                if (counter > 0 && counter % BatchRetrieveCount == 0)
                {
                    AddAlbums(retrievedBatch);
                    _searchService.AddAlbumsToSearchIndex(retrievedBatch);
                    _searchService.AddTracksToSearchIndex(retrievedBatch.SelectMany(a => a.Tracks.Select(t => (t, a))));
                    _messageBus.Publish(new AlbumsAddedEvent(retrievedBatch));

                    counter = 0;
                    retrievedBatch = [];
                }

                retrievedBatch.Add(album);
                counter++;
            }

            if (retrievedBatch.Count > 0)
            {
                AddAlbums(retrievedBatch);
                _searchService.AddAlbumsToSearchIndex(retrievedBatch);
                _searchService.AddTracksToSearchIndex(retrievedBatch.SelectMany(a => a.Tracks.Select(t => (t, a))));
                _messageBus.Publish(new AlbumsAddedEvent(retrievedBatch));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to scan album media library");
        }

        State = ScannerState.Idle;
    }

    private void SearchItems(MediaLibrarySearchItemsEvent e)
    {
        if (e.Id != Id)
        {
            return;
        }

        if (string.IsNullOrEmpty(e.SearchTerms))
        {
            _messageBus.Publish(new AlbumsAddedEvent(Albums.Values.ToList()));
            return;
        }

        var albumIds = _searchService.SearchAlbums(e.SearchTerms);
        var albumResults = new List<Models.Album>();
        foreach (var albumId in albumIds)
        {
            if (Albums.TryGetValue(albumId, out var value))
            {
                albumResults.Add(value);
            }
        }

        _messageBus.Publish(new AlbumSearchResultsEvent(albumResults));

        var trackPairs = _searchService.SearchTracks(e.SearchTerms);
        var trackResults = new List<TrackSearchResult>();
        foreach (var (trackId, albumId) in trackPairs)
        {
            if (!Albums.TryGetValue(albumId, out var album))
            {
                continue;
            }

            var track = album.Tracks.FirstOrDefault(t => t.Id == trackId);
            if (track is not null)
            {
                trackResults.Add(new TrackSearchResult(track, album));
            }
        }

        _messageBus.Publish(new TrackSearchResultsEvent(trackResults));
    }

    private async Task ScanDirectory(AlbumRepository albumRepository, MediaPool pool, string absolutePath,
        List<Models.Album> scannedAlbums, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        foreach (var filePath in Directory.GetFiles(absolutePath))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            try
            {
                await ProcessFile(albumRepository, pool, filePath, scannedAlbums, cancellationToken);
            }
            catch (Exception ex)
            {
                Errors.Add($"Error processing file '{filePath}': {ex.Message}");
            }
        }

        foreach (var directoryPath in Directory.GetDirectories(absolutePath))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            try
            {
                await ScanDirectory(albumRepository, pool, directoryPath, scannedAlbums, cancellationToken);
            }
            catch (Exception ex)
            {
                Errors.Add($"Error accessing directory '{directoryPath}': {ex.Message}");
            }
        }
    }

    private async Task ProcessFile(AlbumRepository albumRepository, MediaPool pool, string filePath,
        List<Models.Album> scannedAlbums, CancellationToken cancellationToken = default)
    {
        if (!FileTypes.IsSupportedFile(filePath))
        {
            return;
        }

        var fileInfo = new FileInfo(filePath);

        if (FileTypes.IsArtworkFile(filePath))
        {
            if (fileInfo.Directory is not null)
            {
                // Key uses relative path to match album.DirectoryPath stored in DB
                var relDir = Path.GetRelativePath(pool.RootPath, fileInfo.Directory.FullName);
                _artworkService.AddArtworkPath(relDir, fileInfo.FullName);
            }

            return;
        }

        _messageBus.Publish(new MediaEngineFileScannedEvent(filePath));

        var albumName = "Unknown";
        var artistName = "Unknown";
        uint year = 0;
        uint disc = 1;

        if (fileInfo.Directory is not null)
        {
            albumName = fileInfo.Directory.Name;
        }

        var track = new Track(fileInfo.Name); // filename only — relative path stored in DB

        // TagLib.File must be disposed to release the native file handle.
        // Run on a separate task with a timeout — TagLib can hang on corrupt or
        // network-backed files with no way to cancel it from the outside.
        using var taglibCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        taglibCts.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            await Task.Run(() =>
            {
                using var mediaFileMetadata = File.Create(new ReadOnlyFileAbstraction(filePath));
                if (mediaFileMetadata is not null)
                {
                    if (mediaFileMetadata.Tag.Album is not null)
                    {
                        albumName = mediaFileMetadata.Tag.Album;
                    }

                    year = mediaFileMetadata.Tag.Year;
                    disc = mediaFileMetadata.Tag.Disc;

                    artistName = mediaFileMetadata.Tag.GetLikelyArtist();
                    track.Name = mediaFileMetadata.Tag.Title;
                    track.Index = (int)mediaFileMetadata.Tag.Track;
                    track.DiscNumber = (int)mediaFileMetadata.Tag.Disc;
                    track.Duration = mediaFileMetadata.Properties.Duration;
                }
            }, taglibCts.Token);
        }
        catch (OperationCanceledException)
        {
            Errors.Add($"Timed out reading tags from '{filePath}' — file skipped.");
        }

        // DirectoryPath stored relative to pool root
        var relativeDir = fileInfo.Directory is not null
            ? Path.GetRelativePath(pool.RootPath, fileInfo.Directory.FullName)
            : string.Empty;

        var added = false;

        var album = await albumRepository.FindAlbumByDirectoryAsync(relativeDir, pool.Id);
        if (album is null)
        {
            album = new Models.Album(albumName, artistName, disc, year, relativeDir)
            {
                MediaPoolId = pool.Id
            };

            var absoluteDir = Path.Combine(pool.RootPath, relativeDir);
            var artworkPath = FileTypes.CreateArtworkFilename(absoluteDir);
            if (System.IO.File.Exists(artworkPath))
            {
                album.ArtworkPath = artworkPath; // stored as absolute — artwork is a specific file location
            }

            added = true;
        }

        album.Disc = disc;
        album.Year = year;
        album.DirectoryPath = relativeDir;

        // Deduplicate by file path only — name-based deduplication would silently
        // drop legitimate same-titled tracks (e.g., same title across disc numbers).
        var existingTrack = album.Tracks.FirstOrDefault(t => t.FilePath == track.FilePath);
        if (existingTrack is null)
        {
            album.Tracks.Add(track);
        }
        else
        {
            existingTrack.Name = track.Name;
            existingTrack.Index = track.Index;
            existingTrack.DiscNumber = track.DiscNumber;
            existingTrack.Duration = track.Duration;
        }

        var removedTrackIds = await albumRepository.AddOrUpdateAsync(album);
        if (removedTrackIds.Count > 0)
        {
            _messageBus.Publish(new TracksRemovedEvent(removedTrackIds.ToArray()));
        }

        // Detach from EF tracking before mutating paths. Without this, EF's identity map
        // returns this same object on the next FindAlbumByNameInPoolAsync call (for the next
        // track in the same album), and the subsequent SaveChanges would write the absolute
        // paths back to the DB — breaking deduplication on every rescan.
        albumRepository.Detach(album);

        // Resolve paths in memory so that events carry absolute paths for immediate playback.
        // The DB retains relative paths; this only affects the in-memory object.
        var resolvedDir = Path.Combine(pool.RootPath, relativeDir);
        album.DirectoryPath = resolvedDir;
        foreach (var t in album.Tracks)
        {
            if (!Path.IsPathRooted(t.FilePath))
            {
                t.FilePath = Path.Combine(resolvedDir, t.FilePath);
            }
        }

        Albums[album.Id] = album;
        if (added)
        {
            scannedAlbums.Add(album);
        }

        if (added)
        {
            _messageBus.Publish(new AlbumAddedEvent(album));
        }
        else
        {
            _messageBus.Publish(new AlbumUpdatedEvent(album));
        }
    }

    private async Task OnAlbumRipCompletedAsync(AlbumRipCompletedEvent e)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var albumRepository = scope.ServiceProvider.GetRequiredService<AlbumRepository>();
        var mediaPoolRepository = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();

        var pool = await mediaPoolRepository.GetByIdAsync(e.PoolId);
        if (pool is null)
        {
            return;
        }

        var scannedAlbums = new List<Models.Album>();
        await ScanDirectory(albumRepository, pool, e.OutputDirectory, scannedAlbums);
        _searchService.AddAlbumsToSearchIndex(scannedAlbums);
        _searchService.AddTracksToSearchIndex(scannedAlbums.SelectMany(a => a.Tracks.Select(t => (t, a))));

        // Find the album we just added and retrieve its artwork
        var relDir = Path.GetRelativePath(pool.RootPath, e.OutputDirectory);
        var newAlbum = await albumRepository.FindAlbumByDirectoryAsync(relDir, e.PoolId);
        if (newAlbum is not null)
        {
            newAlbum.DirectoryPath = e.OutputDirectory; // resolve to absolute for artwork lookup
            await _artworkService.GetArtwork(newAlbum);
        }
    }

    private async Task SaveTagsAsync(SaveTrackTagsRequestedEvent e)
    {
        if (e.Collection is not Models.Album album)
        {
            return;
        }

        // Write tags to each file then immediately re-read them back. The re-read
        // values are what gets persisted to the database, so we only commit what
        // the file actually contains.
        var verified =
            new Dictionary<string, (string TrackName, int TrackIndex, string AlbumName, string AlbumArtist, uint
                AlbumYear)>(
                StringComparer.OrdinalIgnoreCase);

        foreach (var update in e.TrackUpdates)
        {
            if (!System.IO.File.Exists(update.FilePath))
            {
                _logger.LogWarning("Tag write skipped: file not found at '{FilePath}'", update.FilePath);
                continue;
            }

            try
            {
                var read = await Task
                    .Run<(string TrackName, int TrackIndex, string AlbumName, string AlbumArtist, uint AlbumYear)
                        ?>(() =>
                    {
                        using (var file = File.Create(update.FilePath))
                        {
                            if (file is null)
                            {
                                return null;
                            }

                            file.Tag.Title = update.TrackName;
                            file.Tag.Track = (uint)update.TrackIndex;
                            file.Tag.Album = e.NewCollectionName;
                            file.Tag.AlbumArtists = [e.NewCollectionArtist];
                            file.Tag.Year = e.NewCollectionYear;
                            file.Save();
                        }

                        // Re-open from disk to confirm what was actually persisted.
                        using var verify = File.Create(update.FilePath);
                        if (verify is null)
                        {
                            return null;
                        }

                        return (
                            TrackName: verify.Tag.Title ?? string.Empty,
                            TrackIndex: (int)verify.Tag.Track,
                            AlbumName: verify.Tag.Album ?? string.Empty,
                            AlbumArtist: verify.Tag.GetLikelyArtist(),
                            AlbumYear: verify.Tag.Year
                        );
                    });

                if (read is not null)
                {
                    verified[update.FilePath] = read.Value;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to write tags to '{FilePath}'", update.FilePath);
            }
        }

        if (verified.Count == 0)
        {
            return;
        }

        // Persist only what was confirmed written. Load the DB record separately so
        // we don't overwrite stored relative paths with the in-memory absolute ones.
        try
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var albumRepository = scope.ServiceProvider.GetRequiredService<AlbumRepository>();

            var dbAlbum = await albumRepository.GetAlbumByIdAsync(album.Id);
            if (dbAlbum is null)
            {
                return;
            }

            // DB tracks store filename only; match against the filename part of the absolute path.
            foreach (var (filePath, tags) in verified)
            {
                var fileName = Path.GetFileName(filePath);
                var dbTrack = dbAlbum.Tracks.FirstOrDefault(t => t.FilePath == fileName);
                if (dbTrack is null)
                {
                    continue;
                }

                dbTrack.Name = tags.TrackName;
                dbTrack.Index = tags.TrackIndex;
            }

            // Only update album-level fields once every track has been verified.
            if (verified.Count == e.TrackUpdates.Count)
            {
                var anyVerified = verified.Values.First();
                dbAlbum.Name = anyVerified.AlbumName;
                dbAlbum.Artist = anyVerified.AlbumArtist;
                dbAlbum.Year = anyVerified.AlbumYear;
            }

            await albumRepository.AddOrUpdateAsync(dbAlbum);

            // Notify the UI that this album's metadata has changed.
            _messageBus.Publish(new AlbumUpdatedEvent(album));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to persist tag changes to database for album '{AlbumId}'", album.Id);
        }
    }

    private void RescanAlbum(RescanAlbumRequestEvent e)
    {
        if (!Albums.TryGetValue(e.Id, out var albumToRescan))
        {
            _logger.LogWarning("RescanAlbum: album {Id} not found in cache", e.Id);
            return;
        }

        Task.Run(async () =>
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var albumRepository = scope.ServiceProvider.GetRequiredService<AlbumRepository>();
            var mediaPoolRepository = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();

            if (albumToRescan.MediaPoolId is null)
            {
                return;
            }

            var pool = await mediaPoolRepository.GetByIdAsync(albumToRescan.MediaPoolId.Value);
            if (pool is null)
            {
                return;
            }

            // albumToRescan.DirectoryPath is already resolved to absolute in memory
            var currentFileNames = Directory.Exists(albumToRescan.DirectoryPath)
                ? Directory.GetFiles(albumToRescan.DirectoryPath)
                    .Where(f => FileTypes.IsSupportedFile(f) && !FileTypes.IsArtworkFile(f))
                    .Select(Path.GetFileName)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase)
                : [];

            var removedIds = await albumRepository.RemoveStaleTracksAsync(albumToRescan.Id, currentFileNames);
            if (removedIds.Count > 0)
            {
                _messageBus.Publish(new TracksRemovedEvent(removedIds.ToArray()));
            }

            var scannedAlbums = new List<Models.Album>();
            await ScanDirectory(albumRepository, pool, albumToRescan.DirectoryPath, scannedAlbums);
            _searchService.AddAlbumsToSearchIndex(scannedAlbums);
            _searchService.AddTracksToSearchIndex(scannedAlbums.SelectMany(a => a.Tracks.Select(t => (t, a))));
        });
    }

    private void DeleteAlbum(DeleteAlbumRequestEvent e)
    {
        if (!Albums.TryGetValue(e.Id, out var albumToDelete))
        {
            _logger.LogWarning("DeleteAlbum: album {Id} not found in cache", e.Id);
            return;
        }

        Task.Run(async () =>
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var albumRepository = scope.ServiceProvider.GetRequiredService<AlbumRepository>();
            var mediaPoolRepository = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();

            await albumRepository.DeleteAlbumAsync(albumToDelete.Id);
            Albums.TryRemove(e.Id, out _);

            var resolvedPath = albumToDelete.MediaPoolId.HasValue
                ? await mediaPoolRepository.ResolvePathAsync(albumToDelete.MediaPoolId.Value,
                    albumToDelete.DirectoryPath)
                : albumToDelete.DirectoryPath;

            if (Directory.Exists(resolvedPath))
            {
                Directory.Delete(resolvedPath, true);
            }

            _messageBus.Publish(new AlbumRemovedEvent(albumToDelete.Id));
        });
    }

    /// <summary>
    ///     Resolves relative stored paths to absolute paths using the album's pool.
    ///     Safe to call on AsNoTracking entities — EF won't see the changes.
    /// </summary>
    private static void ResolvePaths(Models.Album album, Dictionary<Guid, MediaPool> pools)
    {
        if (album.MediaPoolId is null || !pools.TryGetValue(album.MediaPoolId.Value, out var pool))
        {
            return;
        }

        var absoluteDir = Path.Combine(pool.RootPath, album.DirectoryPath);

        foreach (var track in album.Tracks)
        {
            track.FilePath = Path.Combine(absoluteDir, track.FilePath);
        }

        album.DirectoryPath = absoluteDir;
    }

    private void AddAlbums(params IEnumerable<Models.Album> albums)
    {
        foreach (var album in albums)
        {
            Albums.TryAdd(album.Id, album);
        }
    }

    private sealed class ReadOnlyFileAbstraction(string path) : File.IFileAbstraction
    {
        public string Name => path;
        public Stream ReadStream => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        public Stream WriteStream => throw new NotSupportedException();

        public void CloseStream(Stream stream)
        {
            stream.Close();
        }
    }
}