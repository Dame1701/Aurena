using System.Reactive;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Audora.Core;
using Audora.Core.TypedIds;
using Audora.UI;
using Audora.UI.Utilities;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Microsoft.Extensions.Logging;
using ReactiveUI.Avalonia;

namespace Album.Plugin.Artwork;

public class AlbumArtworkCacheService : IAlbumArtworkCacheService
{
    // Album art is only ever shown in grid thumbnails, so decode it to this width rather than
    // full resolution — keeps grid scrolling smooth on low-power GPUs and caps memory use.
    private const int ArtworkDecodeWidth = 512;

    private readonly Dictionary<AlbumId, AlbumArtworkImage> _artworkCacheStore = new();
    private readonly TimeSpan _evictionPeriod = TimeSpan.FromMinutes(1);
    private readonly Subject<Unit> _evictionTrigger = new();
    private readonly ILogger<AlbumArtworkCacheService> _logger;
    private readonly Lock _sync = new();
    private readonly ITrackStore _trackStore;

    public AlbumArtworkCacheService(ITrackStore albumsVm, ILogger<AlbumArtworkCacheService> logger)
    {
        _logger = logger;
        _trackStore = albumsVm;

        _evictionTrigger
            .Throttle(_evictionPeriod)
            .ObserveOn(AvaloniaScheduler.Instance)
            .Subscribe(_ => RemoveUnusedEntries());
    }

    public IImage? TryGetCachedImage(AlbumId albumId)
    {
        lock (_sync)
        {
            if (_artworkCacheStore.TryGetValue(albumId, out var cached))
            {
                cached.IncrementReferences();
                return cached.Image;
            }
        }

        return null;
    }

    public IImage? GetArtworkImage(AlbumId albumId)
    {
        // Hold the lock for the cache lookup and store/filesystem checks — these are
        // fast. Only the actual bitmap decode is moved outside to avoid blocking
        // ReleaseImage calls on the UI thread.
        string? artworkPath;
        lock (_sync)
        {
            if (_artworkCacheStore.TryGetValue(albumId, out var cached))
            {
                cached.IncrementReferences();
                _evictionTrigger.OnNext(Unit.Default);
                return cached.Image;
            }

            var album = _trackStore.GetItem((Guid)albumId);
            if (album is null || !File.Exists(album.ArtworkPath))
            {
                _evictionTrigger.OnNext(Unit.Default);
                return null;
            }

            artworkPath = album.ArtworkPath;
        }

        // Bitmap decode is the only thing that happens outside the lock.
        var bitmap = BitmapUtilities.CreateFromFile(artworkPath, ArtworkDecodeWidth);
        if (bitmap is null)
        {
            _evictionTrigger.OnNext(Unit.Default);
            return null;
        }

        // Re-acquire to insert — another thread may have decoded the same image
        // concurrently, in which case we discard our copy and use theirs.
        lock (_sync)
        {
            if (_artworkCacheStore.TryGetValue(albumId, out var raceWinner))
            {
                bitmap.Dispose();
                raceWinner.IncrementReferences();
                _evictionTrigger.OnNext(Unit.Default);
                return raceWinner.Image;
            }

            var newArtwork = new AlbumArtworkImage(bitmap);
            _artworkCacheStore.Add(albumId, newArtwork);
            _evictionTrigger.OnNext(Unit.Default);
            return newArtwork.Image;
        }
    }

    public void ReleaseImage(AlbumId albumId)
    {
        lock (_sync)
        {
            if (_artworkCacheStore.TryGetValue(albumId, out var albumArtworkImage))
            {
                albumArtworkImage.DecrementReferences();
            }
        }
    }

    public void PreloadArtwork(AlbumId albumId, string artworkPath)
    {
        if (string.IsNullOrEmpty(artworkPath) || !File.Exists(artworkPath))
        {
            return;
        }

        var bitmap = BitmapUtilities.CreateFromFile(artworkPath, ArtworkDecodeWidth);
        if (bitmap is null)
        {
            return;
        }

        AlbumArtworkImage? evict = null;
        lock (_sync)
        {
            if (_artworkCacheStore.Remove(albumId, out var old))
            {
                evict = old;
            }

            _artworkCacheStore[albumId] = new AlbumArtworkImage(bitmap);
        }

        evict?.Dispose();
    }

    private void RemoveUnusedEntries()
    {
        try
        {
            List<AlbumArtworkImage> toDispose;
            lock (_sync)
            {
                var keysToRemove = new List<AlbumId>();
                foreach (var kvp in _artworkCacheStore)
                {
                    if (kvp.Value.ReferenceCount == 0)
                    {
                        keysToRemove.Add(kvp.Key);
                    }
                }

                toDispose = new List<AlbumArtworkImage>(keysToRemove.Count);
                foreach (var key in keysToRemove)
                {
                    if (_artworkCacheStore.Remove(key, out var referencedImage))
                    {
                        toDispose.Add(referencedImage);
                    }
                }
            }

            // Dispose bitmaps outside the lock — Bitmap.Dispose can be slow.
            foreach (var image in toDispose)
            {
                image.Dispose();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to evict unused artwork cache entries");
        }
    }

    private class AlbumArtworkImage(Bitmap artworkImage) : IDisposable
    {
        public IImage Image { get; } = artworkImage ?? throw new ArgumentNullException(nameof(artworkImage));

        public int ReferenceCount { get; private set; } = 1;

        public void Dispose()
        {
            (Image as Bitmap)?.Dispose();
        }

        public void IncrementReferences()
        {
            ReferenceCount++;
        }

        public void DecrementReferences()
        {
            if (ReferenceCount > 0)
            {
                ReferenceCount--;
            }
        }
    }
}