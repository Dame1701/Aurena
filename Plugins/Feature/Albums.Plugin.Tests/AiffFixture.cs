// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using TagLibFile = TagLib.File;

namespace Albums.Plugin.Tests;

// Writes minimal valid AIFF files that TagLib can open, and optionally stamps tags onto them via TagLib
// itself — the AIFF counterpart of WavFixture, so the scan-pipeline tests run against a real file of the
// one newly-supported format whose bytes can be synthesised honestly. (APE, Musepack and WavPack have no
// encoder in this process, so they are verified against real files by hand instead of faked here.)
//
// Everything is big-endian, AIFF being an IFF format: chunk sizes, the sample count and the 80-bit extended
// sample rate all read the other way round from WAV's little-endian RIFF.
internal static class AiffFixture
{
    // An AIFF-C file, which TagLib 2.3 cannot open: it registers no handler for `.aifc`, and its AIFF reader
    // rejects an AIFF-C body under any extension ("File form type is not AIFF"). So this writes the one thing
    // the scan must survive rather than import — no tags, because there is no way to stamp any on.
    public static void WriteAiffC(string path)
        => WriteSilentAiff(path, TimeSpan.FromMilliseconds(200), 16, true);

    public static void Write(
        string path,
        string? title = null,
        string? album = null,
        string? artist = null,
        uint track = 0,
        uint year = 0,
        int bitsPerSample = 16,
        TimeSpan? duration = null)
    {
        WriteSilentAiff(path, duration ?? TimeSpan.FromMilliseconds(200), bitsPerSample, false);

        if (title is null && album is null && artist is null && track == 0 && year == 0)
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

        if (year > 0)
        {
            f.Tag.Year = year;
        }

        f.Save();
    }

    private static void WriteSilentAiff(string path, TimeSpan duration, int bitsPerSample, bool isAiffC)
    {
        const int sampleRate = 44100;
        const short channels = 2;
        var bytesPerSample = bitsPerSample / 8;
        var frameCount = (int)(sampleRate * duration.TotalSeconds);
        var dataSize = frameCount * channels * bytesPerSample;

        // AIFF-C is the same file with a compression field. `sowt` ("twos" backwards) is uncompressed PCM
        // stored little-endian — what Logic and QuickTime write, and the flavour aiffparse handles. Silence is
        // zeroes whichever way round the bytes go, so it needs no byte-swapping here, only the declaration.
        var commBody = isAiffC ? 24 : 18;
        var fverChunk = isAiffC ? 8 + 4 : 0;
        var formSize = 4 + fverChunk + (8 + commBody) + (8 + 8 + dataSize);

        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var w = new BinaryWriter(fs);
        w.Write("FORM"u8.ToArray());
        WriteBigEndian(w, formSize);
        w.Write(isAiffC ? "AIFC"u8.ToArray() : "AIFF"u8.ToArray());

        if (isAiffC)
        {
            w.Write("FVER"u8.ToArray());
            WriteBigEndian(w, 4);
            WriteBigEndian(w, unchecked((int)0xA2805140));
        }

        w.Write("COMM"u8.ToArray());
        WriteBigEndian(w, commBody);
        WriteBigEndian(w, channels);
        WriteBigEndian(w, frameCount);
        WriteBigEndian(w, (short)bitsPerSample);
        // 44100 as an 80-bit IEEE 754 extended: sign 0, exponent 16398 (15 + the 16383 bias), and an explicit
        // mantissa of 0xAC44 (44100) left-aligned into 64 bits.
        w.Write(new byte[]
        {
            0x40, 0x0E, 0xAC, 0x44, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00
        });

        if (isAiffC)
        {
            w.Write("sowt"u8.ToArray());
            // The human-readable compression name, a Pascal string: a zero length byte, then a pad byte to
            // keep the field an even number of bytes.
            w.Write(new byte[]
            {
                0x00, 0x00
            });
        }

        w.Write("SSND"u8.ToArray());
        WriteBigEndian(w, 8 + dataSize);
        WriteBigEndian(w, 0);
        WriteBigEndian(w, 0);
        w.Write(new byte[dataSize]);
    }

    private static void WriteBigEndian(BinaryWriter w, int value)
        => w.Write(new[]
        {
            (byte)(value >> 24),
            (byte)(value >> 16),
            (byte)(value >> 8),
            (byte)value
        });

    private static void WriteBigEndian(BinaryWriter w, short value)
        => w.Write(new[]
        {
            (byte)(value >> 8),
            (byte)value
        });
}
