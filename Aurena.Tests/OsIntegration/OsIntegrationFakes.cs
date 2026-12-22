// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Playback;
using Aurena.Core.TypedIds;

namespace Aurena.Tests.OsIntegration;

// The recording bridge the whole of Phase 1 is asserted against: every rule the coordinator owns (anchoring,
// percent conversion, volume-source gating, claim/release) is visible as a list of calls, so none of it needs
// an operating system in the loop. Same shape that worked for the share mounters' arg-builders.
internal sealed class FakeNowPlayingBridge : INowPlayingBridge
{
    public NowPlayingCapabilities Capabilities { get; set; }
        = NowPlayingCapabilities.NowPlaying | NowPlayingCapabilities.TransportCommands
                                            | NowPlayingCapabilities.Volume | NowPlayingCapabilities.Seek;

    /// <summary>One entry per <see cref="Enable" />, carrying the <c>acceptCommands</c> it was given.</summary>
    public List<bool> Enables { get; } = [];

    public int Disables { get; private set; }

    public List<NowPlayingTrack?> Tracks { get; } = [];

    public List<PlayerState> States { get; } = [];

    public List<(TimeSpan Elapsed, TimeSpan Duration, bool IsPlaying)> Anchors { get; } = [];

    public List<(float? Volume, bool IsMuted)> Volumes { get; } = [];

    public event EventHandler<NowPlayingCommand>? CommandReceived;

    public void Enable(bool acceptCommands) => Enables.Add(acceptCommands);

    public void Disable() => Disables++;

    public void SetTrack(NowPlayingTrack? track) => Tracks.Add(track);

    public void SetPlaybackState(PlayerState state) => States.Add(state);

    public void SetPositionAnchor(TimeSpan elapsed, TimeSpan duration, bool isPlaying)
        => Anchors.Add((elapsed, duration, isPlaying));

    public void SetVolume(float? volume, bool isMuted) => Volumes.Add((volume, isMuted));

    /// <summary>Stands in for the OS surface pressing one of its own buttons.</summary>
    public void Press(NowPlayingCommand command) => CommandReceived?.Invoke(this, command);

    public void Forget()
    {
        Enables.Clear();
        Disables = 0;
        Tracks.Clear();
        States.Clear();
        Anchors.Clear();
        Volumes.Clear();
    }
}

internal sealed class FakeSleepInhibitor : ISleepInhibitor
{
    public bool IsSupported { get; set; } = true;

    public int Acquires { get; private set; }

    public int Releases { get; private set; }

    public void Acquire() => Acquires++;

    public void Release() => Releases++;
}

// A track that carries its own artist and number, which FakeTrack deliberately does not — the now-playing
// card is the first place in Aurena that shows both.
internal sealed record DescribedTrack(string ArtistName, string AlbumName, int Number, TimeSpan Length)
    : IDescribedTrack
{
    public TrackId Id { get; } = TrackId.Generate();
    public SourceId SourceId { get; } = SharedTestData.Source;
    public string Name => "Sabotage";
    public int Index => Number;
    public int DiscNumber => 1;
    public TimeSpan Duration => Length;
    public string FilePath => "/music/sabotage.flac";
    public int SubsongIndex => 0;
}
