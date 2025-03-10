using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reactive;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Threading;
using Avalonia.Media.Imaging;
using Avalonia.Media;
using Audora.Core.Services;
using Audora.Core.TypedIds;
using Audora.Utilities;

namespace Audora.Cache;

public interface IAlbumArtworkCacheService
{
    IImage? GetArtworkImage(AlbumId albumId);
    void ReleaseImage(AlbumId albumId);
}

public class AlbumArtworkCacheService : IAlbumArtworkCacheService
{
    private readonly TimeSpan _evictionPeriod = TimeSpan.FromMinutes(5);

    private readonly ConcurrentDictionary<AlbumId, AlbumArtworkImage> _artworkCacheStore = new();
    private readonly IMediaLibrary _mediaLibrary;
    private readonly ISubject<Unit> _evictionTrigger;
    private readonly ReaderWriterLockSlim _lock = new();

    public AlbumArtworkCacheService(IMediaLibrary mediaLibrary)
    {
        _mediaLibrary = mediaLibrary;
        
        _evictionTrigger = Subject.Synchronize(new Subject<Unit>());
        _evictionTrigger
            .Throttle(_evictionPeriod)
            .Subscribe(_ => RemoveUnusedEntries());
    }

    public IImage? GetArtworkImage(AlbumId albumId)
    {
        _lock.EnterUpgradeableReadLock();
        try
        {
            if (_artworkCacheStore.TryGetValue(albumId, out var albumArtworkImage))
            {
                if (albumArtworkImage.TryIncrementReferences())
                {
                    if (albumArtworkImage.IsDisposed)
                    {
                        albumArtworkImage.DecrementReferences();
                        return null;
                    }

                    return albumArtworkImage.Image;
                }
                else
                {
                    _lock.EnterWriteLock();
                    try
                    {
                        _artworkCacheStore.TryRemove(albumId, out _);
                    }
                    finally
                    {
                        _lock.ExitWriteLock();
                    }
                }
            }
            
            var album = _mediaLibrary.GetAlbum(albumId);
            if (album is not null && File.Exists(album.ArtworkPath))
            {
                var bitmap = BitmapUtilities.CreateFromFile(album.ArtworkPath);
                if (bitmap is null)
                    return null;

                var newArtwork = new AlbumArtworkImage(bitmap);
                _lock.EnterWriteLock();
                try
                {
                    if (_artworkCacheStore.TryAdd(albumId, newArtwork))
                    {
                        _evictionTrigger.OnNext(Unit.Default);
                        return newArtwork.Image;
                    }
                    else
                    {
                        newArtwork.Dispose();
                        if (_artworkCacheStore.TryGetValue(albumId, out var existingArtwork) &&
                            existingArtwork.TryIncrementReferences())
                        {
                            return existingArtwork.Image;
                        }
                    }
                }
                finally
                {
                    _lock.ExitWriteLock();
                }
            }

            return null;
        }
        finally
        {
            _lock.ExitUpgradeableReadLock();
        }
    }

    public void ReleaseImage(AlbumId albumId)
    {
        _lock.EnterReadLock();
        try
        {
            if (_artworkCacheStore.TryGetValue(albumId, out var albumArtworkImage))
            {
                albumArtworkImage.DecrementReferences();
            }
        }
        finally
        {
            _lock.ExitReadLock();
        }
    }

    private void RemoveUnusedEntries()
    {
        _lock.EnterWriteLock();
        try
        {
            foreach (var key in _artworkCacheStore.Keys)
            {
                if (_artworkCacheStore.TryGetValue(key, out var referencedImage) &&
                    referencedImage.ReferenceCount == 0)
                {
                    if (_artworkCacheStore.TryRemove(
                            new KeyValuePair<AlbumId, AlbumArtworkImage>(key, referencedImage)))
                    {
                        referencedImage.Dispose();
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"AlbumArtworkCacheService.RemoveUnusedEntries() Exception: {ex}");
        }
        finally
        {
            _lock.ExitWriteLock();
        }
    }
    
    private class AlbumArtworkImage(Bitmap artworkImage) : IDisposable
    {
        public IImage Image { get; } = artworkImage ?? throw new ArgumentNullException(nameof(artworkImage));
        private int _referenceCount = 1;
        public int ReferenceCount => _referenceCount;
        private bool _disposed;
        private readonly Lock _instanceLock = new();
        
        public bool TryIncrementReferences()
        {
            lock (_instanceLock)
            {
                if (_disposed)
                    return false;

                Interlocked.Increment(ref _referenceCount);
                return true;
            }
        }
        
        public void DecrementReferences()
        {
            lock (_instanceLock)
            {
                if (_disposed)
                {
                    return;
                }
            }

            Interlocked.Decrement(ref _referenceCount);
        }
        
        public void Dispose()
        {
            lock (_instanceLock)
            {
                if (!_disposed)
                {
                    _disposed = true;
                    (Image as Bitmap)?.Dispose();
                }
            }
        }
        
        public bool IsDisposed
        {
            get
            {
                lock (_instanceLock)
                {
                    return _disposed;
                }
            }
        }
    }
}