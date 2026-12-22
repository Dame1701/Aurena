// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using TagLibFile = TagLib.File;

namespace Albums.Plugin.Tests;

// Writes minimal valid PCM WAV files that TagLib can open, and optionally stamps tags onto them
// via TagLib itself — so the scan-pipeline integration tests run against real files + a real tag
// reader without shipping binary fixtures.
internal static class WavFixture
{
    public static void Write(
        string path,
        string? title = null,
        string? album = null,
        string? artist = null,
        uint track = 0,
        uint disc = 0,
        uint year = 0,
        string[]? genres = null,
        TimeSpan? duration = null,
        double? replayGainTrackGain = null,
        double? replayGainTrackPeak = null,
        double? replayGainAlbumGain = null,
        double? replayGainAlbumPeak = null)
    {
        WriteSilentWav(path, duration ?? TimeSpan.FromMilliseconds(200));

        if (title is null && album is null && artist is null && track == 0 && disc == 0 && year == 0 &&
            genres is null && replayGainTrackGain is null && replayGainTrackPeak is null &&
            replayGainAlbumGain is null && replayGainAlbumPeak is null)
        {
            return;
        }

        using var f = TagLibFile.Create(path);
        if (title is not null)
        {
            f.Tag.Title = title;
        }

        if (album is not null)
        {
            f.Tag.Album = album;
        }

        if (artist is not null)
        {
            f.Tag.AlbumArtists = [artist];
            f.Tag.Performers = [artist];
        }

        if (track > 0)
        {
            f.Tag.Track = track;
        }

        if (disc > 0)
        {
            f.Tag.Disc = disc;
        }

        if (year > 0)
        {
            f.Tag.Year = year;
        }

        if (genres is not null)
        {
            f.Tag.Genres = genres;
        }

        if (replayGainTrackGain is { } trackGain)
        {
            f.Tag.ReplayGainTrackGain = trackGain;
        }

        if (replayGainTrackPeak is { } trackPeak)
        {
            f.Tag.ReplayGainTrackPeak = trackPeak;
        }

        if (replayGainAlbumGain is { } albumGain)
        {
            f.Tag.ReplayGainAlbumGain = albumGain;
        }

        if (replayGainAlbumPeak is { } albumPeak)
        {
            f.Tag.ReplayGainAlbumPeak = albumPeak;
        }

        f.Save();
    }

    private static void WriteSilentWav(string path, TimeSpan duration)
    {
        const int sampleRate = 44100;
        const short channels = 2;
        const short bitsPerSample = 16;
        var byteRate = sampleRate * channels * bitsPerSample / 8;
        var blockAlign = (short)(channels * bitsPerSample / 8);
        var dataSize = (int)(byteRate * duration.TotalSeconds);

        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var w = new BinaryWriter(fs);
        w.Write("RIFF"u8.ToArray());
        w.Write(36 + dataSize);
        w.Write("WAVE"u8.ToArray());
        w.Write("fmt "u8.ToArray());
        w.Write(16);
        w.Write((short)1);
        w.Write(channels);
        w.Write(sampleRate);
        w.Write(byteRate);
        w.Write(blockAlign);
        w.Write(bitsPerSample);
        w.Write("data"u8.ToArray());
        w.Write(dataSize);
        w.Write(new byte[dataSize]);
    }
}