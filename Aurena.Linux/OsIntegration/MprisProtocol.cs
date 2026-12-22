// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Playback;
using Aurena.Core.TypedIds;

namespace Aurena.OsIntegration;

/// <summary>
///     The MPRIS2 wire facts, in one place: the names the specification fixes, and the conversions between
///     Aurena's units and D-Bus's.
///     <para>
///         Everything here is pure, which is the point — a session bus cannot be stood up in a unit test on
///         the developer's Mac, so every rule that <i>can</i> be decided without one is decided here and
///         tested. <see cref="MprisPlayerObject" /> is then only dispatch, and
///         <see cref="MprisNowPlayingBridge" /> only lifecycle.
///     </para>
/// </summary>
internal static class MprisProtocol
{
    /// <summary>The one object every MPRIS player serves. Fixed by the specification, not a choice.</summary>
    internal const string ObjectPath = "/org/mpris/MediaPlayer2";

    internal const string RootInterface = "org.mpris.MediaPlayer2";
    internal const string PlayerInterface = "org.mpris.MediaPlayer2.Player";
    internal const string PropertiesInterface = "org.freedesktop.DBus.Properties";
    internal const string IntrospectableInterface = "org.freedesktop.DBus.Introspectable";

    /// <summary>
    ///     Every well-known name a player may own begins with this. The suffix is the part we choose — see
    ///     <see cref="BusNameFor" />.
    /// </summary>
    private const string BusNamePrefix = "org.mpris.MediaPlayer2.";

    /// <summary>
    ///     The suffix used outside a Flatpak, where nothing constrains it. Not the reverse-DNS app id,
    ///     because on a plain install the MPRIS name is what <c>playerctl -l</c> prints at the user.
    /// </summary>
    private const string PlainBusNameSuffix = "Aurena";

    /// <summary>The basename of the <c>.desktop</c> file installed by the AppImage and the .deb.</summary>
    private const string PlainDesktopEntry = "aurena";

    /// <summary>
    ///     The specification's own "there is no track" path, which is what <c>Metadata</c> carries rather
    ///     than an absent <c>mpris:trackid</c> — the key is mandatory even when nothing is playing.
    /// </summary>
    internal const string NoTrackPath = "/org/mpris/MediaPlayer2/TrackList/NoTrack";

    /// <summary>
    ///     Where per-track object paths are rooted. Each element of a D-Bus object path may hold only
    ///     <c>[A-Za-z0-9_]</c>, so the reverse-DNS app id's dots become slashes exactly as every other
    ///     freedesktop consumer spells it.
    /// </summary>
    private const string TrackPathPrefix = "/io/github/damiencgreen/Aurena/Track/";

    /// <summary>
    ///     The name to own on the session bus.
    ///     <para>
    ///         Inside a Flatpak this is not a preference. The default session-bus policy permits owning only
    ///         <c>org.mpris.MediaPlayer2.$FLATPAK_ID</c>, so the app id — read from the environment rather
    ///         than hardcoded, so it cannot drift from the manifest — is the whole of the suffix. Ask for
    ///         anything else there and the request is refused and the player simply never appears.
    ///     </para>
    /// </summary>
    /// <param name="flatpakId">
    ///     The value of <c>$FLATPAK_ID</c>, or null/empty when not running inside a Flatpak.
    /// </param>
    internal static string BusNameFor(string? flatpakId)
        => BusNamePrefix + (string.IsNullOrWhiteSpace(flatpakId) ? PlainBusNameSuffix : flatpakId.Trim());

    /// <summary>
    ///     The <c>DesktopEntry</c> property: the basename of the installed <c>.desktop</c> file, without the
    ///     extension. It must match what is actually on disk or the shell draws the panel widget with no
    ///     name and no icon — and the two packagings install it under different names.
    /// </summary>
    internal static string DesktopEntryFor(string? flatpakId)
        => string.IsNullOrWhiteSpace(flatpakId) ? PlainDesktopEntry : flatpakId.Trim();

    /// <summary>
    ///     The <c>PlaybackStatus</c> property. Three fixed strings, and a stopped default: a value the
    ///     specification does not define is a value every client mishandles differently.
    /// </summary>
    internal static string PlaybackStatusFor(PlayerState state) => state switch
    {
        PlayerState.Playing => "Playing",
        PlayerState.Paused => "Paused",
        _ => "Stopped"
    };

    /// <summary>
    ///     A stable object path for a track. Built from the id's raw GUID in <c>"N"</c> form — 32 hex digits
    ///     — rather than from <see cref="TrackId.ToString" />, whose <c>tr-</c> prefix and dashes are both
    ///     illegal in a path element and would make every reply a malformed message.
    /// </summary>
    internal static string TrackPathFor(TrackId id) => TrackPathPrefix + ((Guid)id).ToString("N");

    /// <summary>
    ///     D-Bus time is microseconds; Aurena's is <see cref="TimeSpan" />. Negative clamps to zero — the
    ///     specification has no meaning for a negative position or length.
    /// </summary>
    internal static long ToMicroseconds(TimeSpan value)
        => value <= TimeSpan.Zero ? 0L : value.Ticks / (TimeSpan.TicksPerMillisecond / 1000);

    /// <summary>The inverse, for the offsets <c>Seek</c> and <c>SetPosition</c> arrive with.</summary>
    internal static TimeSpan FromMicroseconds(long microseconds)
        => TimeSpan.FromTicks(microseconds * (TimeSpan.TicksPerMillisecond / 1000));

    /// <summary>
    ///     A local path as the <c>file://</c> URI <c>mpris:artUrl</c> requires. Null for no artwork, so the
    ///     key is left out altogether rather than carrying an empty string a client would try to load.
    ///     <para>
    ///         Percent-encoded by <see cref="Uri" />, because album directories have spaces, <c>#</c> and
    ///         <c>?</c> in them far more often than not.
    ///     </para>
    /// </summary>
    internal static string? ArtUrlFor(string? artworkPath)
    {
        if (string.IsNullOrWhiteSpace(artworkPath))
        {
            return null;
        }

        // Rooted only: a relative path in a file:// URI has no agreed meaning, and the receiver's working
        // directory is not ours.
        return Path.IsPathRooted(artworkPath)
            ? new Uri(artworkPath, UriKind.Absolute).AbsoluteUri
            : null;
    }

    /// <summary>
    ///     Turns a method the player object was asked for into the command it stands for. False for anything
    ///     else, including the methods we answer but do not act on (<c>OpenUri</c>) and the ones handled
    ///     elsewhere because they carry arguments (<c>Seek</c>, <c>SetPosition</c>).
    /// </summary>
    internal static bool TryMapMember(string? member, out NowPlayingCommand command)
    {
        switch (member)
        {
            case "Play":
                command = NowPlayingCommand.Play;
                return true;
            case "Pause":
                command = NowPlayingCommand.Pause;
                return true;
            case "PlayPause":
                command = NowPlayingCommand.Toggle;
                return true;
            case "Next":
                command = NowPlayingCommand.Next;
                return true;
            case "Previous":
                command = NowPlayingCommand.Previous;
                return true;
            case "Stop":
                command = NowPlayingCommand.Stop;
                return true;
            default:
                command = default;
                return false;
        }
    }
}
