// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using Aurena.Core;
using Aurena.Core.Playback;
using Tmds.DBus.Protocol;

namespace Aurena.OsIntegration;

/// <summary>
///     Everything the MPRIS object serves, as one immutable value.
///     <para>
///         It exists to cross a thread boundary safely. <see cref="MprisNowPlayingBridge" /> is pushed to
///         from the coordinator's bus lane, while <see cref="MprisPlayerObject" /> answers on whichever
///         thread the D-Bus connection reads on — so rather than lock a pile of fields, each push swaps a
///         whole new instance in and every reply is answered from one coherent snapshot. A reader can never
///         see a title from one track beside the duration of the next.
///     </para>
///     <para>
///         The D-Bus shapes are built here rather than in the dispatcher because they are pure functions of
///         this state, and pure is what can be tested without a session bus.
///     </para>
/// </summary>
/// <param name="Track">What is playing, or null for nothing.</param>
/// <param name="State">Playing, paused or stopped.</param>
/// <param name="Elapsed">Where playback was when this snapshot was anchored.</param>
/// <param name="Duration">The track's full length, or <see cref="TimeSpan.Zero" /> when unknown.</param>
/// <param name="AnchoredAtTicks">
///     <see cref="Stopwatch.GetTimestamp" /> at the moment <paramref name="Elapsed" /> was true, so
///     <see cref="PositionAt" /> can interpolate. A monotonic clock, not the wall clock, because a listener
///     crossing a DST boundary should not make the bar jump an hour.
/// </param>
/// <param name="Volume">The level to report, 0–1, or null when Aurena does not own it.</param>
/// <param name="AcceptCommands">
///     Whether the user let this surface take the media keys. It becomes <c>CanControl</c>, which is how the
///     specification says "show this, but offer no buttons" — the exact shape of Aurena's second toggle.
/// </param>
internal sealed record MprisState(
    NowPlayingTrack? Track,
    PlayerState State,
    TimeSpan Elapsed,
    TimeSpan Duration,
    long AnchoredAtTicks,
    float? Volume,
    bool AcceptCommands)
{
    /// <summary>Nothing playing, nothing claimed — what the object serves before the first push.</summary>
    internal static MprisState Empty { get; } =
        new(null, PlayerState.NoMedia, TimeSpan.Zero, TimeSpan.Zero, 0L, null, false);

    /// <summary>
    ///     What <c>Volume</c> reports. MPRIS makes the property mandatory, so there is no way to express
    ///     "Aurena does not own this level" the way <see cref="NowPlayingCapabilities" /> can: under
    ///     bit-perfect output the fader drives the DAC, and the honest answer to a client asking is the
    ///     full scale it cannot move rather than a number that lies about who is in charge. Writes are
    ///     ignored in that state — see <see cref="MprisPlayerObject" />.
    /// </summary>
    internal double VolumeToReport => Volume ?? 1.0;

    /// <summary>Whether a client's write to <c>Volume</c> should be honoured.</summary>
    internal bool VolumeIsOurs => Volume.HasValue;

    /// <summary>
    ///     Where playback has reached now, interpolated from the anchor.
    ///     <para>
    ///         MPRIS deliberately emits no property change for <c>Position</c> — a client that wants it asks,
    ///         and gets this. Since the coordinator only ever pushes an anchor (on a track change, a play, a
    ///         pause and a seek), serving <see cref="Elapsed" /> raw would hand back a value frozen at the
    ///         last play. So the elapsed wall time since the anchor is added while playing, and clamped to
    ///         the track's length so a bar that has run past the end does not report past it.
    ///     </para>
    /// </summary>
    /// <param name="nowTicks">The current <see cref="Stopwatch.GetTimestamp" /> value.</param>
    internal TimeSpan PositionAt(long nowTicks)
    {
        if (State != PlayerState.Playing || AnchoredAtTicks <= 0)
        {
            return Clamp(Elapsed);
        }

        var sinceAnchor = Stopwatch.GetElapsedTime(AnchoredAtTicks, nowTicks);
        return Clamp(sinceAnchor <= TimeSpan.Zero ? Elapsed : Elapsed + sinceAnchor);
    }

    /// <summary>
    ///     The <c>Metadata</c> dictionary. Keys are omitted rather than carried empty: a client draws a blank
    ///     line for an empty string, but falls back to something sensible for an absent key.
    /// </summary>
    internal Dict<string, VariantValue> BuildMetadata()
    {
        var metadata = new Dict<string, VariantValue>();

        // Mandatory even with nothing playing, which is what the specification's NoTrack path is for.
        metadata.Add(
            "mpris:trackid",
            new ObjectPath(Track is null ? MprisProtocol.NoTrackPath : MprisProtocol.TrackPathFor(Track.Id)));

        if (Track is null)
        {
            return metadata;
        }

        if (Duration > TimeSpan.Zero)
        {
            metadata.Add("mpris:length", MprisProtocol.ToMicroseconds(Duration));
        }

        if (MprisProtocol.ArtUrlFor(Track.ArtworkPath) is { } artUrl)
        {
            metadata.Add("mpris:artUrl", artUrl);
        }

        if (!string.IsNullOrWhiteSpace(Track.Title))
        {
            metadata.Add("xesam:title", Track.Title);
        }

        // An array, not a string — the one xesam key whose type catches everybody out.
        if (!string.IsNullOrWhiteSpace(Track.Artist))
        {
            metadata.Add("xesam:artist", new Array<string> { Track.Artist });
        }

        if (!string.IsNullOrWhiteSpace(Track.CollectionName))
        {
            metadata.Add("xesam:album", Track.CollectionName);
        }

        // 0 means "this source does not number its tracks" (a retro module, a stream), not track zero.
        if (Track.TrackNumber > 0)
        {
            metadata.Add("xesam:trackNumber", Track.TrackNumber);
        }

        return metadata;
    }

    private TimeSpan Clamp(TimeSpan position)
    {
        if (position <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        return Duration > TimeSpan.Zero && position > Duration ? Duration : position;
    }
}
