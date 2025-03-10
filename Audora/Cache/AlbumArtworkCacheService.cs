using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using System.Threading;
using Audora.Core.Services;
using Audora.Core.TypedIds;
using Avalonia.Media;

namespace Audora.Cache;

public interface IAlbumArtworkCacheService
{
    IImage? GetArtworkImage(AlbumId albumId);

    void ReleaseImage(AlbumId albumId);
}

public class AlbumArtworkCacheService : IAlbumArtworkCacheService
{
    private readonly Dictionary<AlbumId, AlbumArtworkImage> _artworkCacheStore = new();
    private readonly ReaderWriterLockSlim _cacheLock = new();

    private readonly IMediaLibrary _mediaLibrary;
    
    private Timer _evictionTimer;

    public AlbumArtworkCacheService(IMediaLibrary mediaLibrary)
    {
        _evictionTimer = new Timer(RemoveUnusedEntries, null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);
        _mediaLibrary = mediaLibrary;
    }
    
    public IImage? GetArtworkImage(AlbumId albumId)
    {
        _cacheLock.EnterUpgradeableReadLock();
        try
        {
            if (_artworkCacheStore.TryGetValue(albumId, out var albumArtworkImage))
            {
                albumArtworkImage.IncrementReferences();
                return albumArtworkImage.Image;
            }
            
            _cacheLock.EnterWriteLock();
            try
            {
                if (!_artworkCacheStore.TryGetValue(albumId, out albumArtworkImage))
                {
                    if (albumArtworkImage == null)
                    {
                        var album = _mediaLibrary.GetAlbum(albumId);
                        if (album is not null)
                        {
                            if (File.Exists(album.ArtworkPath))
                            {
                                using var stream = File.OpenRead(album.ArtworkPath);
                                _artworkCacheStore[albumId] = new AlbumArtworkImage(new Bitmap(stream));
                                
                                return _artworkCacheStore[albumId].Image;
                            }
                        }
                    }
                }
                else
                {
                    albumArtworkImage.IncrementReferences();
                    return albumArtworkImage.Image;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"AlbumArtworkCacheService.GetAlbumArtworkImage() Exception: {ex}");
            }
            finally
            {
                _cacheLock.ExitWriteLock();
            }
        }
        finally
        {
            _cacheLock.ExitUpgradeableReadLock();
        }

        return null;
    }

    public void ReleaseImage(AlbumId albumId)
    {
        _cacheLock.EnterWriteLock();
        try
        {
            if (_artworkCacheStore.TryGetValue(albumId, out var albumArtworkImage))
            {
                albumArtworkImage.DecrementReferences();
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"AlbumArtworkCacheService.ReleaseImage() Exception: {ex}");
        }
        finally
        {
            _cacheLock.ExitWriteLock();
        }
    }

    private void RemoveUnusedEntries(object? state)
    {
        _cacheLock.EnterWriteLock();

        try
        {
            _evictionTimer.Dispose();
            var clearedCount = 0;

            var keys = _artworkCacheStore.Keys.ToArray();
            foreach (var key in keys)
            {
                var referencedImage = _artworkCacheStore[key];
                if (referencedImage.ReferenceCount > 0)
                {
                    continue;
                }

                referencedImage.Dispose();
                clearedCount++;
                _artworkCacheStore.Remove(key);
            }

            if (clearedCount > 0)
            {
                Debug.WriteLine($"Disposed of {clearedCount} cached images");
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"AlbumArtworkCacheService.RemoveUnusedEntries() Exception: {ex}");
        }
        finally
        {  
            _evictionTimer = new Timer(RemoveUnusedEntries, null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);
            _cacheLock.ExitWriteLock();
        }
    }
    
    private class AlbumArtworkImage(Bitmap artworkImage) : IDisposable
    {
        public IImage Image => artworkImage;

        private int _referenceCount = 1;
        
        public int ReferenceCount => _referenceCount;

        public void IncrementReferences() => Interlocked.Increment(ref _referenceCount);
        public void DecrementReferences() => Interlocked.Decrement(ref _referenceCount);

        public void Dispose()
        {
            artworkImage.Dispose();
        }
    }
}

