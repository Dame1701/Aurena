// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Kit.Containers;
using RetroFormats.Plugin.Engine.Mixer;

namespace RetroFormats.Plugin.Tests;

// Pins the Amiga Paula register model the TFMX and Voodoo Supreme Synthesizer agents program: address and
// length writes are latched, and only reach the mixer channel when DMA is switched on or when the playing
// buffer runs out and the mixer raises the end-of-buffer interrupt. A regression here does not crash — it
// plays the wrong sample data — so nothing else in the suite would catch it.
public sealed class PaulaChannelTests
{
    private readonly sbyte[] _first = new sbyte[64];
    private readonly sbyte[] _second = new sbyte[64];

    [Fact]
    public void Registers_written_with_DMA_off_do_not_play()
    {
        // Arrange
        var channel = new Channel();
        var paula = new PaulaChannel(channel);

        // Act
        paula.SetAddress(1, _first, 0);
        paula.SetLength(8);

        // Assert
        Assert.Equal(0u, channel.GetSampleLength());
    }

    [Fact]
    public void Switching_DMA_on_plays_the_latched_buffer_in_words()
    {
        // Arrange
        var channel = new Channel();
        var paula = new PaulaChannel(channel);
        paula.SetAddress(3, _first, 4);
        paula.SetLength(8);

        // Act
        paula.SetDma(true);

        // Assert — Paula lengths count 16-bit words, so 8 words is 16 bytes of sample data.
        Assert.Equal(16u, channel.GetSampleLength());
        Assert.Equal(3, channel.GetSampleNumber());
    }

    [Fact]
    public void A_new_address_waits_for_the_interrupt_rather_than_cutting_in()
    {
        // Arrange
        var channel = new Channel();
        var paula = new PaulaChannel(channel);
        paula.SetAddress(1, _first, 0);
        paula.SetLength(8);
        paula.SetDma(true);

        // Act — the tune queues the next buffer while the first is still playing.
        paula.SetAddress(2, _second, 2);
        paula.SetLength(4);

        // Assert — still the first buffer, until the mixer asks for the next one.
        Assert.Equal(1, channel.GetSampleNumber());
        Assert.Equal(16u, channel.GetSampleLength());

        var next = channel.Interrupt!();
        Assert.NotNull(next);
        Assert.Same(_second, next.NewSampleAddress);
        Assert.Equal(2u, next.StartOffset);
        Assert.Equal(8u, next.Length);
    }

    [Fact]
    public void The_interrupt_stops_the_voice_once_DMA_is_off()
    {
        // Arrange
        var channel = new Channel();
        var paula = new PaulaChannel(channel);
        paula.SetAddress(1, _first, 0);
        paula.SetLength(8);
        paula.SetDma(true);

        // Act
        paula.SetDma(false);

        // Assert — null tells the mixer there is no next buffer, so the voice goes silent.
        Assert.True(channel.IsMuted);
        Assert.Null(channel.Interrupt!());
    }

    [Fact]
    public void The_mixer_calls_the_agents_own_interrupt_handler()
    {
        // Arrange — agents such as TFMX replace the default handler after constructing the channel.
        var channel = new Channel();
        var paula = new PaulaChannel(channel);
        var replacement = new InterruptResult { NewSampleAddress = _second, StartOffset = 0, Length = 2 };
        paula.Interrupt = () => replacement;

        // Act
        var result = channel.Interrupt!();

        // Assert
        Assert.Same(replacement, result);
    }

    [Fact]
    public void A_length_running_past_the_sample_data_is_clamped_rather_than_thrown()
    {
        // Arrange — 40 words is 80 bytes, but only 64 - 16 = 48 remain after the start offset.
        var channel = new Channel();
        var paula = new PaulaChannel(channel);
        paula.SetAddress(1, _first, 16);
        paula.SetLength(40);

        // Act
        paula.SetDma(true);

        // Assert
        Assert.Equal(48u, channel.GetSampleLength());
    }
}
