// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using Aurena.Core;
using Aurena.Core.Playback;
using Aurena.Core.TypedIds;
using Aurena.OsIntegration;
using Tmds.DBus.Protocol;

namespace Aurena.Linux.Tests;

// The snapshot the MPRIS object answers from: the Metadata dictionary it builds, and the interpolated
// Position it reports. Both are pure, so both are tested without a bus.
public sealed class MprisStateTests
{
    private static readonly TimeSpan FourMinutes = TimeSpan.FromMinutes(4);

    private static MprisState Playing(
        NowPlayingTrack? track = null, TimeSpan? elapsed = null, long? anchoredAt = null)
        => new(
            track ?? Track(),
            PlayerState.Playing,
            elapsed ?? TimeSpan.Zero,
            track?.Duration ?? FourMinutes,
            anchoredAt ?? Stopwatch.GetTimestamp(),
            0.5f,
            true);

    private static NowPlayingTrack Track(
        string title = "Sabotage",
        string collection = "Ill Communication",
        string artist = "Beastie Boys",
        int trackNumber = 8,
        TimeSpan? duration = null,
        string? artworkPath = "/art/ill.jpg")
        => new(TrackId.Generate(), title, collection, artist, trackNumber, duration ?? FourMinutes, artworkPath);

    private static Dictionary<string, VariantValue> MetadataOf(MprisState state)
        => state.BuildMetadata().ToDictionary(pair => pair.Key, pair => pair.Value);

    // ── Metadata ─────────────────────────────────────────────────────────────────

    [NotOnWindowsFact]
    public void TheCardCarriesWhatTheDesktopDrawsItFrom()
    {
        var metadata = MetadataOf(Playing());

        Assert.Equal("Sabotage", metadata["xesam:title"].GetString());
        Assert.Equal("Ill Communication", metadata["xesam:album"].GetString());
        Assert.Equal(8, metadata["xesam:trackNumber"].GetInt32());
        Assert.Equal(240_000_000L, metadata["mpris:length"].GetInt64());
    }

    // The one xesam key whose type catches everybody out: an array of strings, not a string. A client
    // reading it as 'as' gets nothing at all from a plain 's'.
    [NotOnWindowsFact]
    public void TheArtistIsAnArrayNotAString()
    {
        var artist = MetadataOf(Playing())["xesam:artist"];

        Assert.Equal(VariantValueType.Array, artist.Type);
        Assert.Equal("Beastie Boys", artist.GetItem(0).GetString());
    }

    // Mandatory even with nothing playing, which is what the specification's NoTrack path is for — an
    // absent mpris:trackid is a malformed card, not an empty one.
    [NotOnWindowsFact]
    public void WithNothingPlaying_TheCardIsTheSpecifiedNoTrack()
    {
        var metadata = MetadataOf(MprisState.Empty);

        Assert.Equal(MprisProtocol.NoTrackPath, metadata["mpris:trackid"].GetObjectPath().ToString());
        Assert.DoesNotContain("xesam:title", metadata.Keys);
    }

    // Omitted, not empty: a client draws a blank line for an empty string but falls back to something
    // sensible for a key that isn't there. A retro module has no artist, no artwork and no numbering.
    [NotOnWindowsFact]
    public void WhatIsNotKnown_IsLeftOutRatherThanCarriedEmpty()
    {
        var metadata = MetadataOf(Playing(
            Track(artist: "", collection: "", trackNumber: 0, artworkPath: null)));

        Assert.DoesNotContain("xesam:artist", metadata.Keys);
        Assert.DoesNotContain("xesam:album", metadata.Keys);
        Assert.DoesNotContain("xesam:trackNumber", metadata.Keys);
        Assert.DoesNotContain("mpris:artUrl", metadata.Keys);

        // Still a well-formed card: the title and the mandatory id remain.
        Assert.Equal("Sabotage", metadata["xesam:title"].GetString());
        Assert.Contains("mpris:trackid", metadata.Keys);
    }

    // A stream, or a retro module whose length is unknown. Zero is not a length, and a client that reads one
    // draws a bar that is already finished.
    [NotOnWindowsFact]
    public void AnUnknownDuration_CarriesNoLength()
        => Assert.DoesNotContain("mpris:length", MetadataOf(Playing(Track(duration: TimeSpan.Zero))).Keys);

    // ── Position ─────────────────────────────────────────────────────────────────

    // MPRIS emits no property change for Position — a client asks, and gets this. Since the coordinator only
    // ever pushes an anchor, returning the raw Elapsed would hand back a value frozen at the last play.
    [Fact]
    public void WhilePlaying_ThePositionRunsOnFromTheAnchor()
    {
        var anchor = Stopwatch.GetTimestamp();
        var state = Playing(elapsed: TimeSpan.FromSeconds(30), anchoredAt: anchor);

        var position = state.PositionAt(anchor + Stopwatch.Frequency * 2);

        Assert.InRange(position, TimeSpan.FromSeconds(31.5), TimeSpan.FromSeconds(32.5));
    }

    // Paused is the whole point of the anchor carrying a state: the bar must stop where it is, however long
    // the pause lasts.
    [Fact]
    public void WhilePaused_ThePositionStaysWhereItWas()
    {
        var anchor = Stopwatch.GetTimestamp();
        var state = Playing(elapsed: TimeSpan.FromSeconds(30), anchoredAt: anchor)
            with { State = PlayerState.Paused };

        Assert.Equal(TimeSpan.FromSeconds(30), state.PositionAt(anchor + Stopwatch.Frequency * 3600));
    }

    // A track that ended while nothing pushed a new anchor. Reporting past the end would have a panel draw
    // its bar off the end of the widget. The clock is moved forward rather than the anchor back: Stopwatch
    // ticks count from boot, so an anchor an hour in the past is negative on a freshly started machine,
    // which PositionAt reads as "no anchor".
    [Fact]
    public void ThePositionNeverRunsPastTheEndOfTheTrack()
    {
        var anchor = Stopwatch.GetTimestamp();
        var state = Playing(elapsed: TimeSpan.FromSeconds(30), anchoredAt: anchor);

        Assert.Equal(FourMinutes, state.PositionAt(anchor + Stopwatch.Frequency * 3600));
    }

    // ── Volume ───────────────────────────────────────────────────────────────────

    // MPRIS makes Volume mandatory, so there is no way to say "Aurena does not own this level" the way the
    // capability flag can. Under bit-perfect output the fader drives the DAC, and the honest answer to a
    // client is the full scale it cannot move — with writes refused rather than fighting the hardware.
    [Fact]
    public void WhenTheLevelIsNotOurs_FullScaleIsReportedAndWritesAreRefused()
    {
        var state = Playing() with { Volume = null };

        Assert.Equal(1.0, state.VolumeToReport);
        Assert.False(state.VolumeIsOurs);
    }

    [Fact]
    public void WhenTheLevelIsOurs_ItIsReportedAndWritable()
    {
        var state = Playing() with { Volume = 0.25f };

        Assert.Equal(0.25, state.VolumeToReport, 3);
        Assert.True(state.VolumeIsOurs);
    }
}
