using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using System.Threading;
using Audora.Core.Services;
using Audora.Core.TypedIds;
using Audora.Utilities;
using Avalonia.Media;

namespace Audora.Cache;

public interface IAlbumArtworkCacheService
{
    IImage? GetArtworkImage(AlbumId albumId);
    void ReleaseImage(AlbumId albumId);
}

public class AlbumArtworkCacheService : IAlbumArtworkCacheService
{
    private readonly ConcurrentDictionary<AlbumId, AlbumArtworkImage> _artworkCacheStore = new();
    
    private int _createdImageCount;
    private int _disposedImageCount;
    
    private readonly IMediaLibrary _mediaLibrary;
    private Timer _evictionTimer;

    public AlbumArtworkCacheService(IMediaLibrary mediaLibrary)
    {
        _evictionTimer = new Timer(RemoveUnusedEntries, null, TimeSpan.FromSeconds(10), Timeout.InfiniteTimeSpan);
        _mediaLibrary = mediaLibrary;
    }
    
    public IImage? GetArtworkImage(AlbumId albumId)
    {
        if (_artworkCacheStore.TryGetValue(albumId, out var albumArtworkImage))
        {
            albumArtworkImage.IncrementReferences();
            return albumArtworkImage.Image;
        }

        var album = _mediaLibrary.GetAlbum(albumId);
        if (album is not null && File.Exists(album.ArtworkPath))
        {
            var bitmap = BitmapUtilities.CreateFromFile(album.ArtworkPath);
            if (bitmap is not null)
            {
                var newArtwork = new AlbumArtworkImage(bitmap);
                if (_artworkCacheStore.TryAdd(albumId, newArtwork))
                {
                    Interlocked.Increment(ref _createdImageCount);
                    return newArtwork.Image;
                }
                
                newArtwork.Dispose();
                return _artworkCacheStore[albumId].Image;
            }
        }

        return null;
    }

    public void ReleaseImage(AlbumId albumId)
    {
        if (_artworkCacheStore.TryGetValue(albumId, out var albumArtworkImage))
        {
            albumArtworkImage.DecrementReferences();
        }
    }

    private void RemoveUnusedEntries(object? state)
    {
        Debug.WriteLine($"Created {_createdImageCount} images");

        _disposedImageCount = 0;
        _createdImageCount = 0;
        
        try
        {
            _evictionTimer.Dispose();
            foreach (var key in _artworkCacheStore.Keys.ToArray())
            {
                if (_artworkCacheStore.TryGetValue(key, out var referencedImage) && referencedImage.ReferenceCount == 0)
                {
                    if (_artworkCacheStore.TryRemove(key, out referencedImage))
                    {
                        referencedImage.Dispose();
                        _disposedImageCount++;
                    }
                }
            }

            if (_disposedImageCount == 0)
            {
                return;
            }
            Debug.WriteLine($"Disposed of {_disposedImageCount} images");
            
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"AlbumArtworkCacheService.RemoveUnusedEntries() Exception: {ex}");
        }
        finally
        {
            _evictionTimer = new Timer(RemoveUnusedEntries, null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);
        }
    }
    
    private class AlbumArtworkImage(Bitmap artworkImage) : IDisposable
    {
        public IImage Image => artworkImage;

        private int _referenceCount = 1;
        public int ReferenceCount => _referenceCount;

        public void IncrementReferences() => Interlocked.Increment(ref _referenceCount);
        public void DecrementReferences() => Interlocked.Decrement(ref _referenceCount);

        public void Dispose() => artworkImage.Dispose();
    }
}