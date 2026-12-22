// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata.TrueAudio;
using TagLibFile = TagLib.File;

namespace Albums.Plugin.Tests;

// Writes TTA files with a real, spec-correct TTA1 header, and optionally stamps tags onto them through
// TagLib itself — the TTA counterpart of WavFixture/AiffFixture.
//
// The header is the honest part and the only part that matters here: TagLib reads the 22-byte header and the
// tags at each end, and never looks at a frame. The frame bytes are filler, because compressing real TTA
// frames needs the TTA encoder, which this process does not have — the same position APE, Musepack and
// WavPack are in, where decoding is verified by hand against real files instead. What *is* pinned here is
// everything the library actually derives from a .tta: duration, rate, width, channels, and the tags.
internal static class TtaFixture
{
    private const int HeaderBytes = 22;

    /// <summary>A file whose header claims a format it isn't, to pin the per-file failure the scan must survive.</summary>
    public static void WriteNotTta(string path)
        => System.IO.File.WriteAllBytes(path, [.. "NOTTA1"u8, .. new byte[64]]);

    public static void Write(
        string path,
        string? title = null,
        string? album = null,
        string? artist = null,
        uint track = 0,
        uint year = 0,
        int bitsPerSample = 16,
        int channels = 2,
        int sampleRate = 44100,
        TimeSpan? duration = null)
    {
        WriteHeaderOnly(path, bitsPerSample, channels, sampleRate,
            duration ?? TimeSpan.FromMilliseconds(200));

        if (title is null && album is null && artist is null && track == 0 && year == 0)
        {
            return;
        }

        // The reader has to be registered before TagLib will open what we just wrote — the same call the host
        // makes at startup, and idempotent, so every fixture and test can ask for it.
        TrueAudioTagSupport.Ensure();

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

        if (year > 0)
        {
            f.Tag.Year = year;
        }

        f.Save();
    }

    // TTA1, little-endian throughout: magic, format (1 = integer samples), channels, bits per sample,
    // sample rate, sample count, then a CRC32 of the preceding 18 bytes. The CRC is written as zero — the
    // reader deliberately does not verify it (a bad header CRC still decodes), and writing a real one here
    // would only test our own CRC implementation against itself.
    private static void WriteHeaderOnly(
        string path, int bitsPerSample, int channels, int sampleRate, TimeSpan duration)
    {
        var sampleCount = (uint)Math.Round(duration.TotalSeconds * sampleRate);

        using var stream = System.IO.File.Create(path);
        using var writer = new BinaryWriter(stream);

        writer.Write("TTA1"u8);
        writer.Write((ushort)1);
        writer.Write((ushort)channels);
        writer.Write((ushort)bitsPerSample);
        writer.Write((uint)sampleRate);
        writer.Write(sampleCount);
        writer.Write(0u);

        // Filler standing in for the seek table and frames. Sized from the sample count so the average
        // bitrate the reader reports is in a believable range rather than absurd.
        var fillerBytes = (int)Math.Max(64, sampleCount * channels * (bitsPerSample / 8) / 2);
        writer.Write(new byte[fillerBytes]);

        if (writer.BaseStream.Position < HeaderBytes)
        {
            throw new InvalidOperationException("TTA fixture wrote a short header.");
        }
    }
}
