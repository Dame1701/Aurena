// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Playback;

/// <summary>
///     The operating system's own now-playing surface — macOS's Control Centre tile, the Windows media
///     overlay, the GNOME/Plasma panel widget — and, because every one of those platforms routes its media
///     keys to whoever owns that surface, the way Aurena comes to own F7/F8/F9 as well.
///     <para>
///         Platform-selected like <see cref="IOutputDeviceRate" /> and <c>IShareMounter</c>, with a null
///         implementation where there is nothing to talk to. Nothing here is a request to <i>play</i>
///         anything: the bridge is a projection outwards plus <see cref="CommandReceived" /> coming back.
///     </para>
///     <para>
///         Every push method is a fire-and-forget statement of current state, safe to call with the same
///         value twice, and does nothing while the surface is not claimed. An implementation owns its own
///         thread requirements (macOS's <c>MediaPlayer</c> calls must reach the AppKit main thread) so no
///         caller has to think about them per call site.
///     </para>
/// </summary>
public interface INowPlayingBridge
{
    /// <summary>
    ///     What this platform can honour. A null bridge reports <see cref="NowPlayingCapabilities.None" />,
    ///     which is how the settings UI knows to explain itself instead of offering switches that do nothing.
    /// </summary>
    NowPlayingCapabilities Capabilities { get; }

    /// <summary>
    ///     Claim the surface. Idempotent, and safe to call again to change <paramref name="acceptCommands" />.
    ///     <para>
    ///         <paramref name="acceptCommands" /> false means <i>show state, take no buttons</i> — the user
    ///         wants the tile but wants the media keys left to another player. It is a separate argument
    ///         rather than a separate method because on two of the three platforms showing and listening are
    ///         one claim, and the back-end is the only place that knows how to split them.
    ///     </para>
    /// </summary>
    void Enable(bool acceptCommands);

    /// <summary>
    ///     Release the surface completely — clear the metadata <b>and</b> drop the command handlers.
    ///     Idempotent.
    ///     <para>
    ///         Both halves, always. A bridge that stopped pushing but left its handlers registered would go
    ///         on swallowing the media keys while showing nothing: a half-off state worse than either end.
    ///     </para>
    /// </summary>
    void Disable();

    /// <summary>
    ///     What is playing now, or null for nothing — the stopped signal, which clears the card rather than
    ///     leaving the last track on screen.
    /// </summary>
    void SetTrack(NowPlayingTrack? track);

    /// <summary>
    ///     Whether it is playing, paused or stopped. Pushed on every change: macOS in particular does not
    ///     infer this, and a surface that believes nothing is playing hands the media keys back to whoever
    ///     does — the single most common way this feature is got wrong.
    /// </summary>
    void SetPlaybackState(PlayerState state);

    /// <summary>
    ///     Where playback is, as an anchor rather than a stream: all three platforms interpolate the bar
    ///     themselves from "it was at <paramref name="elapsed" /> of <paramref name="duration" />, and it
    ///     <paramref name="isPlaying" /> or it isn't". So this is pushed on a track change, a play, a pause
    ///     and a seek — never per position tick.
    /// </summary>
    void SetPositionAnchor(TimeSpan elapsed, TimeSpan duration, bool isPlaying);

    /// <summary>
    ///     The level to advertise, 0–1, or <c>null</c> for "do not advertise a volume control at all".
    ///     <para>
    ///         Null is for bit-perfect output, where the fader drives the DAC's own volume
    ///         (<see cref="AudioVolumeSource.Device" />) or nothing at all: an OS slider there would be
    ///         fighting the hardware over a level Aurena does not own.
    ///     </para>
    /// </summary>
    void SetVolume(float? volume, bool isMuted);

    /// <summary>
    ///     A button was pressed, a key hit, or the bar dragged. Raised on an arbitrary OS thread — a handler
    ///     treats it as an entry point from outside and does not touch lane-owned state.
    /// </summary>
    event EventHandler<NowPlayingCommand>? CommandReceived;
}
