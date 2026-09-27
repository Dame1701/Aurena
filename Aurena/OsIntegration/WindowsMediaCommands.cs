// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Playback;

namespace Aurena.OsIntegration;

/// <summary>
///     The button codes Windows sends back from its media overlay, mapped to Aurena's verbs.
///     <para>
///         Here in the host rather than beside the SMTC code in <c>Aurena.Platform.Windows</c>, and keyed on
///         <see cref="int" /> rather than on <c>SystemMediaTransportControlsButton</c>, for one reason: that
///         project targets <c>net10.0-windows</c>, which <c>Aurena.Tests</c> cannot reference — so anything
///         left inside it is code no test on any machine can reach. Pulling the mapping across the boundary
///         is what makes the Windows arm testable at all, exactly as <see cref="MacMediaShim" /> does for the
///         Objective-C shim's own codes.
///     </para>
///     <para>
///         The numbers are the WinRT enumeration's ABI values, which are fixed — a shipped COM ABI cannot
///         renumber. The tests spell them as literals so this side cannot drift into agreeing with itself.
///     </para>
/// </summary>
internal static class WindowsMediaCommands
{
    // Windows.Media.SystemMediaTransportControlsButton. Record, FastForward, Rewind, ChannelUp and
    // ChannelDown exist in the enumeration and are deliberately absent below: Aurena advertises none of
    // them, so a press cannot arrive, and inventing a meaning for one would be inventing a feature.
    private const int Play = 0;
    private const int Pause = 1;
    private const int Stop = 2;
    private const int Next = 6;
    private const int Previous = 7;

    /// <summary>
    ///     Turns a button code into the command it stands for, or false for one this build does not act on —
    ///     which is ignored rather than guessed at, inside a callback Windows is waiting on.
    /// </summary>
    internal static bool TryMapButton(int button, out NowPlayingCommand command)
    {
        switch (button)
        {
            case Play:
                command = NowPlayingCommand.Play;
                return true;
            case Pause:
                command = NowPlayingCommand.Pause;
                return true;
            case Stop:
                command = NowPlayingCommand.Stop;
                return true;
            case Next:
                command = NowPlayingCommand.Next;
                return true;
            case Previous:
                command = NowPlayingCommand.Previous;
                return true;
            default:
                command = default;
                return false;
        }
    }

    /// <summary>
    ///     <c>MediaPlaybackStatus</c>'s value for a player state. Windows draws the overlay's play/pause
    ///     glyph from this and, like macOS, hands the media keys to whoever claims to be playing.
    /// </summary>
    internal static int PlaybackStatusFor(PlayerState state) => state switch
    {
        // Windows.Media.MediaPlaybackStatus: Closed 0, Changing 1, Stopped 2, Playing 3, Paused 4.
        PlayerState.Playing => 3,
        PlayerState.Paused => 4,
        _ => 2
    };
}
