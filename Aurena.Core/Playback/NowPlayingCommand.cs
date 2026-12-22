// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Playback;

/// <summary>Which transport verb the OS surface asked for. See <see cref="NowPlayingCommand" />.</summary>
public enum NowPlayingCommandKind
{
    Play,
    Pause,

    /// <summary>
    ///     Play or pause, whichever the current state calls for. Its own verb rather than a caller-side
    ///     translation because it is what a media key and MPRIS <c>PlayPause</c> actually send, and only the
    ///     receiving end knows the state at the moment it arrives.
    /// </summary>
    Toggle,
    Next,
    Previous,
    Stop,

    /// <summary>Go to <see cref="NowPlayingCommand.Position" />, an absolute offset into the current track.</summary>
    Seek,

    /// <summary>Set the level to <see cref="NowPlayingCommand.Volume" />.</summary>
    SetVolume
}

/// <summary>
///     A transport request coming <i>in</i> from the OS surface — a media key, a Control Centre button, a
///     dragged position bar, <c>playerctl</c>. Raised on whatever thread the platform notifies on, so the
///     receiver treats it as an external entry point.
///     <para>
///         One value type with named factories rather than a record hierarchy: there are eight verbs, two of
///         them carry a single number, and a back-end raises them from a native callback where an allocation
///         per button press is pure cost.
///     </para>
/// </summary>
public readonly record struct NowPlayingCommand
{
    private NowPlayingCommand(NowPlayingCommandKind kind, TimeSpan position, float volume)
    {
        Kind = kind;
        Position = position;
        Volume = volume;
    }

    public NowPlayingCommandKind Kind { get; }

    /// <summary>The absolute offset asked for. Meaningful only for <see cref="NowPlayingCommandKind.Seek" />.</summary>
    public TimeSpan Position { get; }

    /// <summary>
    ///     The level asked for, 0–1. Meaningful only for <see cref="NowPlayingCommandKind.SetVolume" />.
    /// </summary>
    public float Volume { get; }

    public static NowPlayingCommand Play { get; } = new(NowPlayingCommandKind.Play, TimeSpan.Zero, 0f);

    public static NowPlayingCommand Pause { get; } = new(NowPlayingCommandKind.Pause, TimeSpan.Zero, 0f);

    public static NowPlayingCommand Toggle { get; } = new(NowPlayingCommandKind.Toggle, TimeSpan.Zero, 0f);

    public static NowPlayingCommand Next { get; } = new(NowPlayingCommandKind.Next, TimeSpan.Zero, 0f);

    public static NowPlayingCommand Previous { get; } = new(NowPlayingCommandKind.Previous, TimeSpan.Zero, 0f);

    public static NowPlayingCommand Stop { get; } = new(NowPlayingCommandKind.Stop, TimeSpan.Zero, 0f);

    public static NowPlayingCommand Seek(TimeSpan position)
        => new(NowPlayingCommandKind.Seek, position, 0f);

    public static NowPlayingCommand SetVolume(float volume)
        => new(NowPlayingCommandKind.SetVolume, TimeSpan.Zero, volume);
}
