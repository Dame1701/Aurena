// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Aurena.Tests.Core;

// The retro mixer renders 16-bit and the playback bus carries float, so every chiptune block goes through
// this conversion on its way to the speakers. A wrong scale here is a whole class of tune playing quiet,
// loud, or distorted, with nothing else on the path to reveal it.
public class PcmConvertTests
{
    [Fact]
    public void S16LeToF32Le_MapsFullScaleSymmetrically()
    {
        // Arrange — the extremes plus silence
        var source = S16(short.MinValue, 0, short.MaxValue);

        // Act
        var floats = Floats(PcmConvert.S16LeToF32Le(source));

        // Assert — dividing by 32768 puts the negative extreme exactly on -1 and the positive one a single
        // step short of +1, which is the standard mapping and why the scale is not 32767.
        Assert.Equal(-1f, floats[0]);
        Assert.Equal(0f, floats[1]);
        Assert.Equal(32767f / 32768f, floats[2]);
    }

    [Fact]
    public void S16LeToF32Le_WidensEveryBlockToTwiceItsByteLength()
    {
        // The byte count doubling is what forces the retro provider to convert before it counts bytes
        // rather than after — its position and seek maths are derived from the count it hands out.
        var source = S16(1, 2, 3, 4);

        // Act
        var converted = PcmConvert.S16LeToF32Le(source);

        // Assert
        Assert.Equal(source.Length * 2, converted.Length);
    }

    [Fact]
    public void S16LeToF32Le_TrailingOddByte_IsDroppedRatherThanReadPast()
    {
        // A partial sample can only arrive from a truncated render; converting it would read past the
        // block. One dropped byte is inaudible, a buffer overrun is not.
        var source = new byte[] { 0x00, 0x40, 0x7F };

        // Act
        var floats = Floats(PcmConvert.S16LeToF32Le(source));

        // Assert
        Assert.Single(floats);
        Assert.Equal(0.5f, floats[0]);
    }

    [Fact]
    public void S16LeToF32Le_BlockTooShortForASample_IsEmpty()
        => Assert.Empty(PcmConvert.S16LeToF32Le([0x01]));

    private static byte[] S16(params short[] samples)
    {
        var bytes = new byte[samples.Length * sizeof(short)];
        Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    private static float[] Floats(byte[] bytes)
    {
        var floats = new float[bytes.Length / sizeof(float)];
        Buffer.BlockCopy(bytes, 0, floats, 0, bytes.Length);
        return floats;
    }
}
