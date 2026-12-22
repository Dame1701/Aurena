// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Playback;
using Serilog;

namespace Aurena.OsIntegration;

/// <summary>
///     macOS's own now-playing surface — the Control Centre tile, the lock screen, the menu-bar widget —
///     and, because macOS routes F7/F8/F9 to whoever owns it, Aurena's claim on the media keys.
///     <para>
///         A thin translation onto <see cref="MacMediaShim" />: units out of <see cref="TimeSpan" /> into
///         seconds, and the shim's command codes back into <see cref="NowPlayingCommand" />. Everything
///         awkward — the hop to the AppKit main thread, decoding the cover off it — is the shim's job, so
///         there is nothing here that needs a thread of its own.
///     </para>
/// </summary>
internal sealed class MacNowPlayingBridge : INowPlayingBridge
{
    private readonly bool _available;

    // Held for the life of this singleton because the shim keeps the pointer: a delegate marshalled and
    // then collected leaves macOS calling into freed memory the next time a key is pressed.
    private readonly MacMediaShim.CommandCallback _callback;

    // Whether the surface is claimed, which is also whether the shim has been loaded at all. Every push
    // is dropped while it is false, so MediaPlayer.framework is dlopen'd on the first Enable rather than
    // at start-up — it is a real load, and it has no business on the launch path of a feature that is
    // off by default.
    private bool _active;

    public MacNowPlayingBridge()
    {
        _callback = OnNativeCommand;

        // A file check, not a load. It answers the same question honestly — a build without the shim
        // (someone passed BuildMacMediaShim=false, or an older publish) reports no capability and the
        // settings section says so, rather than the first toggle throwing DllNotFoundException at the user.
        _available = File.Exists(Path.Combine(AppContext.BaseDirectory, MacMediaShim.Library));
    }

    /// <summary>
    ///     No <see cref="NowPlayingCapabilities.Volume" />: <c>MPRemoteCommandCenter</c> has no volume
    ///     command and <c>MPNowPlayingInfoCenter</c> no volume key — on macOS the level in that tile is the
    ///     <i>system's</i>, which is not Aurena's to move.
    /// </summary>
    public NowPlayingCapabilities Capabilities
        => _available
            ? NowPlayingCapabilities.NowPlaying | NowPlayingCapabilities.TransportCommands
                                                | NowPlayingCapabilities.Seek
            : NowPlayingCapabilities.None;

    public event EventHandler<NowPlayingCommand>? CommandReceived;

    public void Enable(bool acceptCommands)
    {
        if (!_available)
        {
            return;
        }

        // Installed before the surface is claimed, so a key pressed the instant it appears has somewhere
        // to land. Re-installing the same pointer is free.
        MacMediaShim.aurena_np_set_command_callback(_callback);
        MacMediaShim.aurena_np_enable(acceptCommands);
        _active = true;
    }

    public void Disable()
    {
        if (!_active)
        {
            return;
        }

        _active = false;
        MacMediaShim.aurena_np_disable();
    }

    public void SetTrack(NowPlayingTrack? track)
    {
        if (!_active)
        {
            return;
        }

        if (track is null)
        {
            MacMediaShim.aurena_np_clear_track();
            return;
        }

        MacMediaShim.aurena_np_set_track(
            track.Title,
            track.CollectionName,
            track.Artist,
            track.TrackNumber,
            track.Duration.TotalSeconds,
            track.ArtworkPath);
    }

    public void SetPlaybackState(PlayerState state)
    {
        if (_active)
        {
            // Pushed on every change, never inferred: macOS hands the media keys back to whoever it
            // believes is playing, and an app that never says so is not that app.
            MacMediaShim.aurena_np_set_state(MacMediaShim.StateCode(state));
        }
    }

    public void SetPositionAnchor(TimeSpan elapsed, TimeSpan duration, bool isPlaying)
    {
        if (_active)
        {
            MacMediaShim.aurena_np_set_anchor(elapsed.TotalSeconds, duration.TotalSeconds, isPlaying);
        }
    }

    /// <summary>
    ///     Nothing to do: macOS offers no volume control on this surface (see <see cref="Capabilities" />),
    ///     so there is no level to advertise and nothing that could fight the DAC.
    /// </summary>
    public void SetVolume(float? volume, bool isMuted)
    {
    }

    // Called by the shim on the AppKit main thread. Nothing may escape from here: an exception crossing
    // back into native code takes the process down, and it would do it from inside a handler macOS is
    // waiting on.
    private void OnNativeCommand(int command, double value)
    {
        try
        {
            if (MacMediaShim.TryMapCommand(command, value, out var mapped))
            {
                CommandReceived?.Invoke(this, mapped);
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Now playing: a {Command} from the system could not be handled", command);
        }
    }
}
