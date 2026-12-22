// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Playback;
using Aurena.OsIntegration;

namespace Aurena.Windows.Tests;

// The mapping from Windows' media-button codes to Aurena's verbs. It is plain logic, kept apart from the SMTC
// interop so it can be tested without a Windows runtime.
//
// The numbers are Windows' own COM ABI values and are written as literals for the same reason MacMediaShimTests
// writes the shim's: they are the contract, so a renumbering here has to fail loudly rather than quietly agree
// with itself. Nothing here loads anything, so it all runs on any machine.
public sealed class WindowsMediaCommandsTests
{
    // SystemMediaTransportControlsButton.
    [Theory]
    [InlineData(0, NowPlayingCommandKind.Play)]
    [InlineData(1, NowPlayingCommandKind.Pause)]
    [InlineData(2, NowPlayingCommandKind.Stop)]
    [InlineData(6, NowPlayingCommandKind.Next)]
    [InlineData(7, NowPlayingCommandKind.Previous)]
    public void EachButton_MapsToItsCommand(int button, NowPlayingCommandKind expected)
    {
        Assert.True(WindowsMediaCommands.TryMapButton(button, out var command));
        Assert.Equal(expected, command.Kind);
    }

    // Record (3), FastForward (4), Rewind (5), ChannelUp (8) and ChannelDown (9) are real members of the
    // enumeration that Aurena never enables, so a press cannot arrive — and if one somehow did, inventing a
    // meaning for it would be inventing a feature. Ignored, because this runs inside a callback Windows waits on.
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public void AButtonAurenaNeverOffers_IsIgnored(int button)
        => Assert.False(WindowsMediaCommands.TryMapButton(button, out _));

    // MediaPlaybackStatus. Windows draws the overlay's glyph from this and, like macOS, hands the media keys
    // to whoever claims to be playing — so a state that never gets pushed is a surface that loses the keys.
    [Theory]
    [InlineData(PlayerState.Playing, 3)]
    [InlineData(PlayerState.Paused, 4)]
    [InlineData(PlayerState.NoMedia, 2)]
    public void EachPlayerState_HasItsPlaybackStatus(PlayerState state, int expected)
        => Assert.Equal(expected, WindowsMediaCommands.PlaybackStatusFor(state));
}
