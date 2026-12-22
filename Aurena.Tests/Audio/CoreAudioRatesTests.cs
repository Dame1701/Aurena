// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio;
using Aurena.Core.Configuration;

namespace Aurena.Tests.Audio;

// CoreAudio reports the rates a device offers as ranges rather than values, because a device is allowed to
// accept anything between two bounds. These pin the arithmetic that turns either shape into a list, without
// needing an audio device to ask.
public sealed class CoreAudioRatesTests
{
    private static readonly IReadOnlyList<int> Candidates = AudioOutputSettings.StandardSampleRates;

    [Fact]
    public void DegenerateRanges_AreTheRatesThemselves()
    {
        // What real hardware reports: one range per rate, both ends the same. This is the list Audio MIDI
        // Setup shows, and on the Mac this was written on it is exactly these four.
        var ranges = new[] { (44100.0, 44100.0), (48000.0, 48000.0), (88200.0, 88200.0), (96000.0, 96000.0) };

        Assert.Equal([44100, 48000, 88200, 96000], CoreAudioRates.FromRanges(ranges, Candidates));
    }

    [Fact]
    public void AGenuineSpan_OffersTheKnownRatesInsideIt()
    {
        // An interface with an adjustable clock reports a true range. Every rate between 44.1 and 96 kHz is
        // legal, but a picker needs values, so the offered list is the candidates that fall inside.
        var rates = CoreAudioRates.FromRanges([(44100.0, 96000.0)], Candidates);

        Assert.Equal([44100, 48000, 88200, 96000], rates);
        Assert.DoesNotContain(176400, rates);
        Assert.DoesNotContain(192000, rates);
    }

    [Fact]
    public void RangesAreMergedAndOrdered_WhateverOrderTheyArrive()
    {
        // Nothing promises the device lists them in order, and overlapping ranges must not double up.
        var ranges = new[] { (96000.0, 96000.0), (44100.0, 48000.0), (48000.0, 48000.0) };

        Assert.Equal([44100, 48000, 96000], CoreAudioRates.FromRanges(ranges, Candidates));
    }

    [Fact]
    public void NonsenseRanges_ContributeNothing()
    {
        // A device mid-change can report zeroes or an inverted range; neither is a rate.
        var ranges = new[] { (0.0, 0.0), (96000.0, 44100.0), (-1.0, 48000.0) };

        Assert.Empty(CoreAudioRates.FromRanges(ranges, Candidates));
    }

    [Fact]
    public void NoRanges_MeansNoListToOffer()
        => Assert.Empty(CoreAudioRates.FromRanges([], Candidates));
}
