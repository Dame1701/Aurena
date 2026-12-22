// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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

internal sealed class AlbumArtworkCacheService : IAlbumArtworkCacheService, IDisposable
{
    // Album art is only ever shown in grid thumbnails, so decode it to this width rather than
    // full resolution — keeps grid scrolling smooth on low-power GPUs and caps memory use.
    private const int ArtworkDecodeWidth = 512;

    // Hard ceiling on resident decoded bitmaps. At ~512px each (~1MB) this caps the cache near
    // ~400MB worst case, which matters at very large libraries: a fast scroll would otherwise
    // decode and retain an image per album passed (the periodic sweep alone can't keep up).
    // Only unreferenced (off-screen) entries are evicted, so on-screen art is never dropped.
    private const int MaxCacheEntries = 400;

    private readonly RefCountedLruCache<AlbumId, AlbumArtworkImage> _cache = new(MaxCacheEntries);

    // Sample (not Throttle) so the sweep fires once per period even during a continuous scroll;
    // Throttle only fires after a quiet gap, which a steady stream of decodes starves indefinitely.
    private readonly TimeSpan _evictionPeriod = TimeSpan.FromMinutes(1);
    private readonly Subject<Unit> _evictionTrigger = new();
    private readonly IDisposable _evictionSubscription;
    private readonly ILogger<AlbumArtworkCacheService> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly Lock _sync = new();
    private readonly AlbumTrackStore _trackStore;

    public AlbumArtworkCacheService(
        AlbumTrackStore trackStore, IMediaPoolService mediaPoolService, ILogger<AlbumArtworkCacheService> logger)
    {
        _logger = logger;
        _mediaPoolService = mediaPoolService;
        _trackStore = trackStore;

        _evictionSubscription = _evictionTrigger
            .Sample(_evictionPeriod)
            .ObserveOn(AvaloniaScheduler.Instance)
            .Subscribe(_ => RemoveUnusedEntries());
    }

    public void Dispose()
    {
        _evictionSubscription.Dispose();
        _evictionTrigger.Dispose();
    }

    public IImage? TryGetCachedImage(AlbumId albumId)
    {
        lock (_sync)
        {
            return _cache.TryAcquire(albumId, out var cached) ? cached.Image : null;
        }
    }

    public IImage? GetArtworkImage(AlbumId albumId)
    {
        // Hold the lock for the cache lookup and store/filesystem checks — these are
        // fast. Only the actual bitmap decode is moved outside to avoid blocking
        // ReleaseImage calls on the UI thread.
        string? artworkPath;
        lock (_sync)
        {
            if (_cache.TryAcquire(albumId, out var cached))
            {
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
        var newArtwork = new AlbumArtworkImage(bitmap, artworkPath, writeTimeUtc);
        List<AlbumArtworkImage> evicted;
        lock (_sync)
        {
            if (_cache.TryAcquire(albumId, out var raceWinner))
            {
                bitmap.Dispose();
                _evictionTrigger.OnNext(Unit.Default);
                return raceWinner.Image;
            }

            // Held by the caller that asked for it, until its ReleaseImage.
            evicted = _cache.Add(albumId, newArtwork, references: 1);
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
            _cache.Release(albumId);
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
            if (_cache.TryPeek(albumId, out var existing)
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

        var image = new AlbumArtworkImage(bitmap, artworkPath, writeTimeUtc);
        List<AlbumArtworkImage> discarded;
        lock (_sync)
        {
            // A preload is held by nobody, so a fresh entry starts at zero references and stays evictable.
            // A replaced entry keeps its holders: they release by album id, onto this new entry.
            discarded = _cache.TryPeek(albumId, out _)
                ? _cache.Replace(albumId, image)
                : _cache.Add(albumId, image, references: 0);
        }

        DisposeAll(discarded);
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
                toDispose = _cache.RemoveUnreferenced();
            }

            // Dispose bitmaps outside the lock — Bitmap.Dispose can be slow.
            DisposeAll(toDispose);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to evict unused artwork cache entries");
        }
    }

    private sealed class AlbumArtworkImage(Bitmap artworkImage, string sourcePath, DateTime lastWriteTimeUtc)
        : IDisposable
    {
        public IImage Image { get; } = artworkImage ?? throw new ArgumentNullException(nameof(artworkImage));

        // The file this bitmap was decoded from and its modified-time at decode, so a re-preload can tell
        // an unchanged file (skip — the cached bitmap is still valid and may be on-screen) from a genuine
        // artwork change (replace).
        public string SourcePath { get; } = sourcePath;

        public DateTime LastWriteTimeUtc { get; } = lastWriteTimeUtc;

        public void Dispose()
        {
            (Image as Bitmap)?.Dispose();
        }
    }
}
