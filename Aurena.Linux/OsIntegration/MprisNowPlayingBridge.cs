// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using Aurena.Core;
using Aurena.Core.Playback;
using Serilog;
using Tmds.DBus.Protocol;

namespace Aurena.OsIntegration;

/// <summary>
///     The Linux desktop's now-playing surface, which is MPRIS2: the GNOME and Plasma panel widgets, the
///     lock screen, <c>playerctl</c>, and — because a session's media keys are bound to whichever MPRIS
///     player is current — Aurena's claim on play/pause/next.
///     <para>
///         It also earns the Pi 5 kiosk a phone remote: KDE Connect drives MPRIS, so a player on the bus is
///         reachable from a handset without RemoteWeb being exposed at all.
///     </para>
///     <para>
///         The protocol facts live in <see cref="MprisProtocol" />, the answers in <see cref="MprisState" />
///         and the dispatch in <see cref="MprisPlayerObject" />. What is left here is the part that can only
///         be done against a real bus: owning the name, and emitting the two signals that tell a panel to
///         redraw.
///     </para>
///     <para>
///         <b>Threading.</b> Every push arrives on the coordinator's bus lane; every read happens on the
///         connection's own thread. Nothing is locked — each push builds a whole new
///         <see cref="MprisState" /> and swaps it in, so a reader always sees one coherent snapshot.
///     </para>
/// </summary>
internal sealed class MprisNowPlayingBridge : INowPlayingBridge, IDisposable
{
    /// <summary>
    ///     How far the position must jump from where it was predicted to be before it counts as a seek.
    ///     <para>
    ///         The seam carries no reason for an anchor — it is pushed on a track change, a play, a pause and
    ///         a seek alike — but MPRIS wants <c>Seeked</c> only for a discontinuity, and a client that gets
    ///         one per pause redraws its bar for no reason. So the jump is measured rather than announced:
    ///         a play or pause anchors within a tick of where interpolation already had it, while a seek does
    ///         not. Kept local to this back-end because it is the only platform that draws the distinction —
    ///         widening the seam for it would put a Linux concern in Core.
    ///     </para>
    /// </summary>
    private static readonly TimeSpan SeekDiscontinuity = TimeSpan.FromSeconds(1);

    private readonly string _busName;
    private readonly MprisPlayerObject _player;

    // Swapped whole, never mutated in place — see the class remarks. Read on the connection's thread.
    private MprisState _state = MprisState.Empty;

    private DBusConnection? _connection;
    private bool _active;

    public MprisNowPlayingBridge()
    {
        // Read once, from the environment rather than a constant, so the bus name cannot drift from the
        // Flatpak manifest's app id. Outside a Flatpak this is null and the plain name is used.
        var flatpakId = Environment.GetEnvironmentVariable("FLATPAK_ID");
        _busName = MprisProtocol.BusNameFor(flatpakId);

        _player = new MprisPlayerObject(
            () => Volatile.Read(ref _state), MprisProtocol.DesktopEntryFor(flatpakId));
        _player.CommandRequested += OnCommandRequested;
    }

    /// <summary>
    ///     Everything, given a session bus. MPRIS carries metadata, transport verbs, an absolute seek and a
    ///     writable volume — the one platform of the three where the surface has a fader of its own.
    ///     <para>
    ///         Reported against the bus's presence, not a probe of it: <c>DBUS_SESSION_BUS_ADDRESS</c> absent
    ///         means a machine with no session bus at all (a bare service user, a container), where the
    ///         settings section should explain itself rather than offer switches that cannot work.
    ///     </para>
    /// </summary>
    public NowPlayingCapabilities Capabilities
        => DBusAddress.Session is null
            ? NowPlayingCapabilities.None
            : NowPlayingCapabilities.NowPlaying | NowPlayingCapabilities.TransportCommands
                                                | NowPlayingCapabilities.Seek | NowPlayingCapabilities.Volume;

    public event EventHandler<NowPlayingCommand>? CommandReceived;

    public void Enable(bool acceptCommands)
    {
        Swap(_state with { AcceptCommands = acceptCommands });

        if (_active)
        {
            // Already on the bus; the toggle only changed which buttons we answer. CanControl and its
            // siblings all moved, so a panel that has cached them needs telling.
            EmitPlayerPropertiesChanged();
            return;
        }

        if (DBusAddress.Session is not { } address)
        {
            return;
        }

        _active = true;

        try
        {
            _connection = new DBusConnection(address);
            _connection.AddMethodHandler(_player);

            // Not awaited: this runs on the coordinator's lane, and a blocking wait here would stall every
            // other subscriber behind a socket connect. Until the name lands the object is simply not
            // discoverable — pushes in the meantime only update the snapshot it will serve. Discarding the
            // task is safe because RequestNameAsync reports its own failures and never faults.
            _ = RequestNameAsync();
        }
        catch (Exception ex)
        {
            // A session bus that is present but unreachable. Nothing is retried: the surface is optional,
            // and a reconnect loop against a broken bus is worse than its absence.
            Log.Warning(ex, "Now playing: the MPRIS surface could not be claimed on {BusName}", _busName);
            Teardown();
        }
    }

    public void Disable()
    {
        if (!_active)
        {
            return;
        }

        // Both halves, and the name above all: a player that drops its metadata but keeps the name still
        // owns the session's media keys, and would swallow them while showing nothing.
        Teardown();
    }

    public void SetTrack(NowPlayingTrack? track)
    {
        var previous = _state;
        Swap(previous with
        {
            Track = track,
            Duration = track?.Duration ?? TimeSpan.Zero,
            Elapsed = TimeSpan.Zero,
            AnchoredAtTicks = Stopwatch.GetTimestamp()
        });

        // Metadata carries the new title and length together, so one signal covers the whole card.
        EmitPlayerPropertiesChanged();
    }

    public void SetPlaybackState(PlayerState state)
    {
        // Re-anchored at the current interpolated position, not at the old Elapsed: pausing must freeze the
        // bar where it actually is, and resuming must not replay the time spent paused.
        var previous = _state;
        Swap(previous with
        {
            State = state,
            Elapsed = previous.PositionAt(Stopwatch.GetTimestamp()),
            AnchoredAtTicks = Stopwatch.GetTimestamp()
        });

        EmitPlayerPropertiesChanged();
    }

    public void SetPositionAnchor(TimeSpan elapsed, TimeSpan duration, bool isPlaying)
    {
        var previous = _state;
        var now = Stopwatch.GetTimestamp();

        // Measured before the swap, against where the old snapshot had playback — see SeekDiscontinuity.
        var predicted = previous.PositionAt(now);
        var jumped = (elapsed - predicted).Duration() > SeekDiscontinuity;

        Swap(previous with
        {
            Elapsed = elapsed,
            Duration = duration,
            AnchoredAtTicks = now
        });

        // Only on a real discontinuity. A track change cannot be mistaken for one: SetTrack has already
        // re-anchored to zero by the time the coordinator pushes the new track's anchor, so the prediction
        // and the pushed value agree and nothing is emitted.
        if (jumped && duration > TimeSpan.Zero)
        {
            EmitSeeked(elapsed);
        }
    }

    public void SetVolume(float? volume, bool isMuted)
    {
        // Muting is folded into the level rather than carried: MPRIS has no mute of its own, and a fader at
        // zero is what every client draws for it.
        Swap(_state with { Volume = isMuted ? 0f : volume });
        EmitPlayerPropertiesChanged();
    }

    public void Dispose() => Teardown();

    // ── The bus ──────────────────────────────────────────────────────────────────

    private async Task<bool> RequestNameAsync()
    {
        try
        {
            if (_connection is not { } connection)
            {
                return false;
            }

            // None, not Default: a second Aurena on one session should leave the first owning the surface
            // rather than take it away mid-album. TryRequestNameAsync sets the do-not-queue bit itself, so a
            // refusal comes back as false instead of a name handed over an hour later.
            var acquired = await connection
                .TryRequestNameAsync(_busName, RequestNameOptions.None, OnNameLost)
                .ConfigureAwait(false);

            if (!acquired)
            {
                Log.Information(
                    "Now playing: {BusName} is already owned, so another player holds the desktop's media keys",
                    _busName);
            }

            return acquired;
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Now playing: the MPRIS name {BusName} could not be requested", _busName);
            return false;
        }
    }

    // The bus took the name away — another instance replaced us, or the bus restarted. Nothing to tear down
    // beyond the flag: without the name the object is unreachable, and the settings toggle is still on, so
    // this is recorded rather than reflected back into the user's preference.
    private void OnNameLost(string name, object? state)
        => Log.Information("Now playing: the MPRIS name {BusName} was lost", name);

    private void Teardown()
    {
        _active = false;

        var connection = _connection;
        _connection = null;

        // Disposing the connection is what releases the name: it drops the socket, and the bus reclaims
        // every name the connection owned. There is no "unrequest" to call.
        connection?.Dispose();

        Swap(MprisState.Empty);
    }

    private void Swap(MprisState state) => Volatile.Write(ref _state, state);

    private void OnCommandRequested(object? sender, NowPlayingCommand command)
    {
        // Straight through. The dispatcher has already refused anything that arrived while the media-keys
        // toggle was off, by way of CanControl.
        if (_state.AcceptCommands)
        {
            CommandReceived?.Invoke(this, command);
        }
    }

    // ── Signals ──────────────────────────────────────────────────────────────────

    // One signal covering every player property, rather than a diff. The dictionary is small, a panel reads
    // the lot on any change anyway, and tracking which of fourteen values moved would be more code than the
    // bytes it saves. Position is deliberately absent — the specification excludes it, which is why Seeked
    // exists at all.
    private void EmitPlayerPropertiesChanged()
    {
        if (_connection is not { } connection)
        {
            return;
        }

        try
        {
            using var writer = connection.GetMessageWriter();
            writer.WriteSignalHeader(
                path: MprisProtocol.ObjectPath,
                @interface: MprisProtocol.PropertiesInterface,
                member: "PropertiesChanged",
                signature: "sa{sv}as");

            writer.WriteString(MprisProtocol.PlayerInterface);

            var current = Volatile.Read(ref _state);
            var changed = new Dictionary<string, VariantValue>
            {
                ["PlaybackStatus"] = MprisProtocol.PlaybackStatusFor(current.State),
                ["Metadata"] = current.BuildMetadata(),
                ["Volume"] = current.VolumeToReport,
                ["CanControl"] = current.AcceptCommands,
                ["CanPlay"] = current.AcceptCommands,
                ["CanPause"] = current.AcceptCommands,
                ["CanGoNext"] = current.AcceptCommands,
                ["CanGoPrevious"] = current.AcceptCommands,
                ["CanSeek"] = current.AcceptCommands && current.Duration > TimeSpan.Zero
            };

            writer.WriteDictionary(changed);
            // The invalidated-properties array, always empty: every value above is carried by name, so
            // there is never a property a client has to come back and re-read.
            writer.WriteArray(ReadOnlySpan<string>.Empty);

            connection.TrySendMessage(writer.CreateMessage());
        }
        catch (Exception ex)
        {
            // A signal nobody receives is not worth a fault: the next push sends the whole set again.
            Log.Debug(ex, "Now playing: an MPRIS property change could not be emitted");
        }
    }

    private void EmitSeeked(TimeSpan position)
    {
        if (_connection is not { } connection)
        {
            return;
        }

        try
        {
            using var writer = connection.GetMessageWriter();
            writer.WriteSignalHeader(
                path: MprisProtocol.ObjectPath,
                @interface: MprisProtocol.PlayerInterface,
                member: "Seeked",
                signature: "x");

            writer.WriteInt64(MprisProtocol.ToMicroseconds(position));
            connection.TrySendMessage(writer.CreateMessage());
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Now playing: an MPRIS Seeked signal could not be emitted");
        }
    }
}
