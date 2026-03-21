using System.Reactive;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Audora.Core;
using Audora.Core.TypedIds;
using Audora.UI;
using Audora.UI.Utilities;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.ReactiveUI;
using Microsoft.Extensions.Logging;

namespace Album.Plugin.Services;

public class AlbumArtworkCacheService : IAlbumArtworkCacheService
{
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

    public IImage? GetArtworkImage(AlbumId albumId)
    {
        lock (_sync)
        {
            if (_artworkCacheStore.TryGetValue(albumId, out var albumArtworkImage))
            {
                albumArtworkImage.IncrementReferences();
                _evictionTrigger.OnNext(Unit.Default);
                return albumArtworkImage.Image;
            }

            var album = _trackStore.GetItem((Guid)albumId);
            if (File.Exists(album.ArtworkPath))
            {
                var bitmap = BitmapUtilities.CreateFromFile(album.ArtworkPath);
                if (bitmap is not null)
                {
                    var newArtwork = new AlbumArtworkImage(bitmap);
                    _artworkCacheStore.Add(albumId, newArtwork);
                    _evictionTrigger.OnNext(Unit.Default);

                    return newArtwork.Image;
                }
            }
        }

        _evictionTrigger.OnNext(Unit.Default);
        return null;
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