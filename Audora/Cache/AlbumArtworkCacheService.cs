using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reactive;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Avalonia.Media.Imaging;
using Avalonia.Media;
using Audora.Core.Services;
using Audora.Core.TypedIds;
using Audora.Utilities;
using Avalonia.ReactiveUI;

namespace Audora.Cache;

public interface IAlbumArtworkCacheService
{
    IImage? GetArtworkImage(AlbumId albumId);
    void ReleaseImage(AlbumId albumId);
}

public class AlbumArtworkCacheService : IAlbumArtworkCacheService
{
    private readonly TimeSpan _evictionPeriod = TimeSpan.FromMinutes(5);
    private readonly Dictionary<AlbumId, AlbumArtworkImage> _artworkCacheStore = new();
    private readonly IAlbumMediaLibrary _albumMediaLibrary;
    private readonly Subject<Unit> _evictionTrigger = new();
    
    public AlbumArtworkCacheService(IAlbumMediaLibrary albumMediaLibrary)
    {
        _albumMediaLibrary = albumMediaLibrary;
        
       _evictionTrigger
            .Throttle(_evictionPeriod)
            .ObserveOn(AvaloniaScheduler.Instance)
            .Subscribe(_ => RemoveUnusedEntries());
    }

    public IImage? GetArtworkImage(AlbumId albumId)
    {
        if (_artworkCacheStore.TryGetValue(albumId, out var albumArtworkImage))
        {
            albumArtworkImage.IncrementReferences();
            _evictionTrigger.OnNext(Unit.Default);
            return albumArtworkImage.Image;
        }

        var album = _albumMediaLibrary.GetAlbum(albumId);
        if (album is not null && File.Exists(album.ArtworkPath))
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

        _evictionTrigger.OnNext(Unit.Default);
        return null;
    }

    public void ReleaseImage(AlbumId albumId)
    {
        if (_artworkCacheStore.TryGetValue(albumId, out var albumArtworkImage))
        {
            albumArtworkImage.DecrementReferences();
        }
    }

    private void RemoveUnusedEntries()
    {
        try
        {
            var keysToRemove = new List<AlbumId>();
            foreach (var kvp in _artworkCacheStore)
            {
                if (kvp.Value.ReferenceCount == 0)
                {
                    keysToRemove.Add(kvp.Key);
                }
            }

            foreach (var key in keysToRemove)
            {
                if (_artworkCacheStore.Remove(key, out var referencedImage))
                {
                    referencedImage.Dispose();
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"AlbumArtworkCacheService.RemoveUnusedEntries() Exception: {ex}");
        }
    }
    
    private class AlbumArtworkImage(Bitmap artworkImage) : IDisposable
    {
        private int _referenceCount = 1;
        public IImage Image { get; } = artworkImage ?? throw new ArgumentNullException(nameof(artworkImage));
        
        public int ReferenceCount => _referenceCount;
        
        public void IncrementReferences()
        {
            _referenceCount++;
        }
        
        public void DecrementReferences()
        {
            if (_referenceCount > 0)
            {
                _referenceCount--;
            }
        }
        
        public void Dispose()
        {
            (Image as Bitmap)?.Dispose();
        }
    }
}