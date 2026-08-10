// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Reactive;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Utilities;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Microsoft.Extensions.Logging;
using ReactiveUI.Avalonia;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Artwork;

internal class AlbumArtworkCacheService : IAlbumArtworkCacheService
{
    // Album art is only ever shown in grid thumbnails, so decode it to this width rather than
    // full resolution — keeps grid scrolling smooth on low-power GPUs and caps memory use.
    private const int ArtworkDecodeWidth = 512;

    // Hard ceiling on resident decoded bitmaps. At ~512px each (~1MB) this caps the cache near
    // ~400MB worst case, which matters at very large libraries: a fast scroll would otherwise
    // decode and retain an image per album passed (the periodic sweep alone can't keep up).
    // Only unreferenced (off-screen) entries are evicted, so on-screen art is never dropped.
    private const int MaxCacheEntries = 400;

    private readonly Dictionary<AlbumId, AlbumArtworkImage> _artworkCacheStore = new();

    // Sample (not Throttle) so the sweep fires once per period even during a continuous scroll;
    // Throttle only fires after a quiet gap, which a steady stream of decodes starves indefinitely.
    private readonly TimeSpan _evictionPeriod = TimeSpan.FromMinutes(1);
    private readonly Subject<Unit> _evictionTrigger = new();
    private readonly ILogger<AlbumArtworkCacheService> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly Lock _sync = new();
    private readonly AlbumTrackStore _trackStore;

    // Monotonic access stamp for LRU ordering; only ever touched under _sync.
    private long _accessSeq;

    public AlbumArtworkCacheService(
        AlbumTrackStore trackStore, IMediaPoolService mediaPoolService, ILogger<AlbumArtworkCacheService> logger)
    {
        _logger = logger;
        _mediaPoolService = mediaPoolService;
        _trackStore = trackStore;

        _evictionTrigger
            .Sample(_evictionPeriod)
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
                Touch(cached);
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
                Touch(cached);
                _evictionTrigger.OnNext(Unit.Default);
                return cached.Image;
            }

            // Resolve the artwork path from the snapshot's MediaPoolId at read time rather than trusting a
            // freeze-time value: a metadata-edit update may have frozen the album without a MediaPool attached.
            var albumArtworkPath = _trackStore.GetItem((Guid)albumId) is Models.AlbumSnapshot album
                                   && _mediaPoolService.GetById(album.MediaPoolId)?.RootPath is { } root
                ? FileTypes.GetArtworkStorePath(root, albumId)
                : null;
            if (albumArtworkPath is null || !File.Exists(albumArtworkPath))
            {
                _evictionTrigger.OnNext(Unit.Default);
                return null;
            }

            artworkPath = albumArtworkPath;
        }

        var writeTimeUtc = File.GetLastWriteTimeUtc(artworkPath);

        // Bitmap decode is the only thing that happens outside the lock.
        var bitmap = BitmapUtilities.CreateFromFile(artworkPath, ArtworkDecodeWidth);
        if (bitmap is null)
        {
            _evictionTrigger.OnNext(Unit.Default);
            return null;
        }

        // Re-acquire to insert — another thread may have decoded the same image
        // concurrently, in which case we discard our copy and use theirs.
        AlbumArtworkImage newArtwork;
        List<AlbumArtworkImage> evicted;
        lock (_sync)
        {
            if (_artworkCacheStore.TryGetValue(albumId, out var raceWinner))
            {
                bitmap.Dispose();
                raceWinner.IncrementReferences();
                Touch(raceWinner);
                _evictionTrigger.OnNext(Unit.Default);
                return raceWinner.Image;
            }

            newArtwork = new AlbumArtworkImage(bitmap, artworkPath, writeTimeUtc);
            Touch(newArtwork);
            _artworkCacheStore.Add(albumId, newArtwork);
            evicted = EvictLruZeroRefToCapacity();
            _evictionTrigger.OnNext(Unit.Default);
        }

        // Dispose evicted bitmaps outside the lock — Bitmap.Dispose can be slow.
        DisposeAll(evicted);
        return newArtwork.Image;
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

        var writeTimeUtc = File.GetLastWriteTimeUtc(artworkPath);

        lock (_sync)
        {
            // Unchanged file (same path + modified-time) → keep the cached bitmap. Re-decoding and
            // replacing it would dispose a bitmap other views may still be displaying — e.g. the open
            // track-list header, which shares this exact instance — blanking them. A metadata-only save
            // republishes the album with its artwork untouched and lands here, so guard that case.
            if (_artworkCacheStore.TryGetValue(albumId, out var existing)
                && existing.SourcePath == artworkPath
                && existing.LastWriteTimeUtc == writeTimeUtc)
            {
                return;
            }
        }

        var bitmap = BitmapUtilities.CreateFromFile(artworkPath, ArtworkDecodeWidth);
        if (bitmap is null)
        {
            return;
        }

        AlbumArtworkImage? replaced = null;
        List<AlbumArtworkImage> evicted;
        lock (_sync)
        {
            if (_artworkCacheStore.Remove(albumId, out var old))
            {
                replaced = old;
            }

            var image = new AlbumArtworkImage(bitmap, artworkPath, writeTimeUtc);
            Touch(image);
            _artworkCacheStore[albumId] = image;
            evicted = EvictLruZeroRefToCapacity();
        }

        replaced?.Dispose();
        DisposeAll(evicted);
    }

    // Stamps an entry as most-recently-used for LRU ordering. Caller must hold _sync.
    private void Touch(AlbumArtworkImage image)
    {
        image.LastAccess = ++_accessSeq;
    }

    // Trims the cache back to MaxCacheEntries by evicting the least-recently-used unreferenced
    // entries. Referenced (on-screen) entries are never touched, so the cache may briefly sit
    // above the cap if everything resident is in use. Caller must hold _sync; returns the removed
    // images for the caller to dispose outside the lock.
    private List<AlbumArtworkImage> EvictLruZeroRefToCapacity()
    {
        var evicted = new List<AlbumArtworkImage>();

        while (_artworkCacheStore.Count > MaxCacheEntries)
        {
            AlbumId oldestKey = default;
            AlbumArtworkImage? oldest = null;

            foreach (var (key, value) in _artworkCacheStore)
            {
                if (value.ReferenceCount != 0)
                {
                    continue;
                }

                if (oldest is null || value.LastAccess < oldest.LastAccess)
                {
                    oldest = value;
                    oldestKey = key;
                }
            }

            if (oldest is null)
            {
                break;
            }

            _artworkCacheStore.Remove(oldestKey);
            evicted.Add(oldest);
        }

        return evicted;
    }

    private static void DisposeAll(List<AlbumArtworkImage> images)
    {
        foreach (var image in images)
        {
            image.Dispose();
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

    private class AlbumArtworkImage(Bitmap artworkImage, string sourcePath, DateTime lastWriteTimeUtc) : IDisposable
    {
        public IImage Image { get; } = artworkImage ?? throw new ArgumentNullException(nameof(artworkImage));

        // The file this bitmap was decoded from and its modified-time at decode, so a re-preload can tell
        // an unchanged file (skip — the cached bitmap is still valid and may be on-screen) from a genuine
        // artwork change (replace).
        public string SourcePath { get; } = sourcePath;

        public DateTime LastWriteTimeUtc { get; } = lastWriteTimeUtc;

        public int ReferenceCount { get; private set; } = 1;

        public long LastAccess { get; set; }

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