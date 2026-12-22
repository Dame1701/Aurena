// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Security.Cryptography;
using System.Text;
using Aurena.Core;

namespace Subsonic.Plugin;

// An on-disk cache of completed transcodes, keyed by (track, profile, bitrate cap, source file state). The
// first play transcodes progressively straight to the client while teeing the bytes to a temp file; on a
// clean finish that file is committed here, so a repeat play is served as a real file — with Content-Length
// and HTTP range, hence seek — instead of re-encoding into another headerless progressive stream. The cache
// is size-capped and evicts least-recently-used entries (each hit touches the file's access time). It's
// best-effort throughout: any filesystem error degrades to "not cached", never to a failed stream.
internal sealed class SubsonicTranscodeCache
{
    // A conservative default: enough to hold a healthy working set of recently-played tracks without letting
    // the cache grow unbounded. Eviction keeps the directory under this after every commit.
    private const long DefaultMaxBytes = 512L * 1024 * 1024;

    private const string TempSuffix = ".tmp";
    private readonly Lock _evictLock = new();
    private readonly long _maxBytes;

    private readonly string _root;

    public SubsonicTranscodeCache()
        : this(Path.Combine(AurenaPaths.DataDirectory, "subsonic-transcode-cache"), DefaultMaxBytes)
    {
    }

    public SubsonicTranscodeCache(string root, long maxBytes)
    {
        _root = root;
        _maxBytes = maxBytes;
        Directory.CreateDirectory(_root);
    }

    // The cache key for a stream: the track and the resolved profile decide the encoder, the bitrate cap the
    // rate, and the source file's timestamp+size invalidate the entry if the file is replaced (a re-scan, an
    // edit) without a separate purge. Hashed so it's a safe file name.
    public string KeyFor(string trackId, Guid profileId, int maxBitRateKbps, string sourcePath)
    {
        long ticks = 0;
        long length = 0;
        try
        {
            var info = new FileInfo(sourcePath);
            if (info.Exists)
            {
                ticks = info.LastWriteTimeUtc.Ticks;
                length = info.Length;
            }
        }
        catch
        {
            // An unreadable source just contributes zeroes — the key stays stable and valid.
        }

        var raw = $"{trackId}|{profileId}|{maxBitRateKbps}|{ticks}|{length}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
    }

    // The path of a committed entry for the key, or null when there's no cache hit. A hit touches the access
    // time so eviction treats it as recently used.
    public string? TryGetComplete(string key)
    {
        var path = Path.Combine(_root, key);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            File.SetLastAccessTimeUtc(path, DateTime.UtcNow);
        }
        catch
        {
            // Touch is only an eviction hint; a failure to update it doesn't stop us serving the hit.
        }

        return path;
    }

    // A fresh temp file to tee an in-flight transcode into. Named with the temp suffix so eviction never
    // touches a partial write. Returns null (caching disabled for this stream) if the file can't be created.
    public FileStream? CreateTemp(out string tempPath)
    {
        tempPath = Path.Combine(_root, $"{Guid.NewGuid():N}{TempSuffix}");
        try
        {
            return new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        }
        catch
        {
            return null;
        }
    }

    // Promotes a completed temp file to a committed entry and evicts back under the cap. A concurrent play of
    // the same key just overwrites with identical bytes.
    public void Commit(string tempPath, string key)
    {
        try
        {
            File.Move(tempPath, Path.Combine(_root, key), true);
        }
        catch
        {
            Discard(tempPath);
            return;
        }

        EvictToCap();
    }

    // Drops a temp file that won't be committed (the client disconnected, the encode failed, or the tee's disk
    // write faulted).
    public void Discard(string tempPath)
    {
        try
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
        catch
        {
            // A leaked temp is harmless: it carries the temp suffix, so eviction ignores it, and the next run
            // over the same key overwrites nothing it depends on.
        }
    }

    // Deletes least-recently-used committed entries until the directory is under the cap. Temp files (in-flight
    // writes) are excluded. A file that can't be deleted (open on Windows) is skipped — it'll be reconsidered
    // next commit. Serialised so two concurrent commits don't both try to shrink the same set.
    private void EvictToCap()
    {
        lock (_evictLock)
        {
            var files = new DirectoryInfo(_root).GetFiles()
                .Where(f => !f.Name.EndsWith(TempSuffix, StringComparison.Ordinal))
                .OrderBy(f => f.LastAccessTimeUtc)
                .ToList();

            var total = files.Sum(f => f.Length);
            foreach (var file in files)
            {
                if (total <= _maxBytes)
                {
                    break;
                }

                try
                {
                    var length = file.Length;
                    file.Delete();
                    total -= length;
                }
                catch
                {
                    // Skip an entry we can't delete; it stays counted and is retried on a later commit.
                }
            }
        }
    }
}