// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using RetroFormats.Plugin.Engine.Mixer;

namespace RetroFormats.Plugin.Tests;

// SampleHelper reinterprets a sample buffer as 8- or 16-bit and slices from an offset. These tests
// pin the same-type (no reinterpret) paths, where the semantics are unambiguous: the returned span
// is a view over the source starting at the offset.
public sealed class SampleHelperTests
{
    [Fact]
    public void ConvertTo16Bit_ShortArray_ReturnsViewFromOffset()
    {
        // Arrange
        short[] sample = [10, 20, 30, 40];

        // Act
        var span = SampleHelper.ConvertSampleTypeTo16Bit(sample, 1);

        // Assert
        Assert.Equal(3, span.Length);
        Assert.Equal(20, span[0]);
        Assert.Equal(40, span[2]);
    }

    [Fact]
    public void ConvertTo8Bit_SByteArray_ReturnsViewFromOffset()
    {
        // Arrange
        sbyte[] sample = [-5, 0, 5, 127];

        // Act
        var span = SampleHelper.ConvertSampleTypeTo8Bit(sample, 2);

        // Assert
        Assert.Equal(2, span.Length);
        Assert.Equal(5, span[0]);
        Assert.Equal(127, span[1]);
    }

    [Fact]
    public void ConvertTo16Bit_ShortArray_ViewSharesStorageWithSource()
    {
        // Arrange
        short[] sample = [1, 2, 3];

        // Act
        var span = SampleHelper.ConvertSampleTypeTo16Bit(sample, 0);
        span[0] = 99;

        // Assert — the returned span is a view, not a copy, so writes flow back to the source array.
        Assert.Equal(99, sample[0]);
    }

    [Fact]
    public void ConvertTo8Bit_ZeroOffset_ReturnsWholeBuffer()
    {
        // Arrange
        sbyte[] sample = [1, 2, 3, 4];

        // Act
        var span = SampleHelper.ConvertSampleTypeTo8Bit(sample, 0);

        // Assert
        Assert.Equal(4, span.Length);
    }
}