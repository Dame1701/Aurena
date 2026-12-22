// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Playback;
using Aurena.OsIntegration;

namespace Aurena.Mac.Tests;

// The wire format between AurenaMediaShim.m and the managed side. Only one half of it can be tested from
// here, which is exactly why the numbers below are written as literals rather than as the constants they
// are compared against: they are the contract, and a renumbering on this side has to fail loudly rather
// than agree with itself. The Objective-C half is pinned by the enum in that file's header comment.
//
// Nothing here loads the shim — both methods are pure, so these run on any machine.
public sealed class MacMediaShimTests
{
    [Theory]
    [InlineData(0, NowPlayingCommandKind.Play)]
    [InlineData(1, NowPlayingCommandKind.Pause)]
    [InlineData(2, NowPlayingCommandKind.Toggle)]
    [InlineData(3, NowPlayingCommandKind.Next)]
    [InlineData(4, NowPlayingCommandKind.Previous)]
    [InlineData(5, NowPlayingCommandKind.Stop)]
    [InlineData(6, NowPlayingCommandKind.Seek)]
    public void EachCode_MapsToItsCommand(int code, NowPlayingCommandKind expected)
    {
        Assert.True(MacMediaShim.TryMapCommand(code, 0, out var mapped));
        Assert.Equal(expected, mapped.Kind);
    }

    [Fact]
    public void Seek_CarriesThePositionInSeconds()
    {
        Assert.True(MacMediaShim.TryMapCommand(6, 90.5, out var mapped));

        Assert.Equal(TimeSpan.FromSeconds(90.5), mapped.Position);
    }

    // macOS hands back whatever the bar reported. A position that is not a real offset must not reach the
    // play service as one.
    [Theory]
    [InlineData(-4.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ASeekToNowhere_LandsAtTheStartRatherThanPassingNonsenseOn(double position)
    {
        Assert.True(MacMediaShim.TryMapCommand(6, position, out var mapped));

        Assert.Equal(TimeSpan.Zero, mapped.Position);
    }

    // A shim newer than the managed half. Ignored, because this runs inside a callback macOS is waiting on.
    [Theory]
    [InlineData(7)]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public void ACodeThisBuildDoesNotKnow_IsIgnored(int code)
        => Assert.False(MacMediaShim.TryMapCommand(code, 0, out _));

    [Theory]
    [InlineData(PlayerState.Playing, 1)]
    [InlineData(PlayerState.Paused, 2)]
    [InlineData(PlayerState.NoMedia, 0)]
    public void EachPlayerState_HasItsShimCode(PlayerState state, int expected)
        => Assert.Equal(expected, MacMediaShim.StateCode(state));
}
