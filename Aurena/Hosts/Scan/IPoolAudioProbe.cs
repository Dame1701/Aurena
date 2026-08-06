// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Aurena.Hosts.Scan;

// Answers "does this media pool hold decodable audio?" so the scan tab can default deep loudness on for an
// audio pool while leaving a non-audio one (retro modules, an empty or artwork-only folder) a fast plain
// scan. Abstracted so the filesystem walk is off the UI thread in the app and stubbed in tests.
internal interface IPoolAudioProbe
{
    // True when the pool's directory tree holds at least one file with a supported music extension
    // (mp3/flac/m4a/…). A missing or unreadable pool reads as no audio.
    Task<bool> HasAudioFilesAsync(string rootPath);
}

// Walks the pool's directory on a background thread, short-circuiting on the first music file it finds — fast
// for an audio pool, and only a full listing (never a read) when a pool has none. FileTypes.IsMusicFile is
// the single source of truth for what counts as audio.
internal sealed class FileSystemPoolAudioProbe : IPoolAudioProbe
{
    public Task<bool> HasAudioFilesAsync(string rootPath)
        => Task.Run(() =>
        {
            try
            {
                return Directory
                    .EnumerateFiles(rootPath, "*", SearchOption.AllDirectories)
                    .Any(FileTypes.IsMusicFile);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // Missing, unreadable or malformed path — treat as no audio rather than faulting the load.
                return false;
            }
        });
}
