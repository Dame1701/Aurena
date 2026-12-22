// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Playback;
using Aurena.Core.TypedIds;
using Aurena.OsIntegration;

namespace Aurena.Linux.Tests;

// The MPRIS wire rules that can be decided without a session bus — which is all of them except owning the
// name. A developer Mac has no D-Bus to stand up, so this is the whole of Phase 3's automated cover and the
// reason the protocol facts were pulled out of the bridge in the first place.
public sealed class MprisProtocolTests
{
    // Not a preference. Flatpak's default session-bus policy permits owning only
    // org.mpris.MediaPlayer2.$FLATPAK_ID, so asking for anything else inside the sandbox is refused and the
    // player silently never appears — the single most likely way this feature breaks in the packaged build.
    [Fact]
    public void InsideAFlatpak_TheBusNameIsTheOneThePolicyAllows()
        => Assert.Equal(
            "org.mpris.MediaPlayer2.io.github.damiencgreen.Aurena",
            MprisProtocol.BusNameFor("io.github.damiencgreen.Aurena"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void OutsideAFlatpak_TheBusNameIsThePlainOne(string? flatpakId)
        => Assert.Equal("org.mpris.MediaPlayer2.Aurena", MprisProtocol.BusNameFor(flatpakId));

    // DesktopEntry must match the .desktop basename actually installed, or the shell draws the panel widget
    // with no name and no icon. The two packagings install it under different names.
    [Fact]
    public void TheDesktopEntryFollowsThePackaging()
    {
        Assert.Equal("io.github.damiencgreen.Aurena",
            MprisProtocol.DesktopEntryFor("io.github.damiencgreen.Aurena"));
        Assert.Equal("aurena", MprisProtocol.DesktopEntryFor(null));
    }

    // ── Units ────────────────────────────────────────────────────────────────────

    // D-Bus time is microseconds. Getting this wrong by 1000 is the classic MPRIS bug: the bar either
    // crawls or finishes instantly, and nothing else misbehaves to point at it.
    [Fact]
    public void TimeIsCarriedInMicroseconds()
    {
        Assert.Equal(90_500_000L, MprisProtocol.ToMicroseconds(TimeSpan.FromSeconds(90.5)));
        Assert.Equal(TimeSpan.FromSeconds(90.5), MprisProtocol.FromMicroseconds(90_500_000L));
    }

    [Theory]
    [InlineData(-4)]
    [InlineData(0)]
    public void ANegativeOrZeroDuration_IsZeroMicroseconds(int seconds)
        => Assert.Equal(0L, MprisProtocol.ToMicroseconds(TimeSpan.FromSeconds(seconds)));

    // ── The track path ───────────────────────────────────────────────────────────

    // A D-Bus object path element may hold only [A-Za-z0-9_]. TrackId.ToString() is "tr-" plus a dashed
    // GUID, so using it directly would put two illegal characters in every reply and make the message
    // malformed rather than merely wrong.
    [Fact]
    public void ATrackPath_IsALegalObjectPath()
    {
        var path = MprisProtocol.TrackPathFor(TrackId.Generate());

        Assert.StartsWith("/io/github/damiencgreen/Aurena/Track/", path);
        Assert.DoesNotContain("-", path);
        Assert.All(path.Split('/', StringSplitOptions.RemoveEmptyEntries),
            element => Assert.True(
                element.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'),
                $"'{element}' is not a legal object path element"));
    }

    [Fact]
    public void ATrackPath_IsStableForTheSameTrackAndDiffersBetweenTracks()
    {
        var id = TrackId.Generate();

        Assert.Equal(MprisProtocol.TrackPathFor(id), MprisProtocol.TrackPathFor(id));
        Assert.NotEqual(MprisProtocol.TrackPathFor(id), MprisProtocol.TrackPathFor(TrackId.Generate()));
    }

    // ── Artwork ──────────────────────────────────────────────────────────────────

    // Album directories have spaces and '#' in them far more often than not, and an unencoded URI is one a
    // client quietly fails to load.
    [NotOnWindowsFact]
    public void ArtworkIsAFileUriWithItsAwkwardCharactersEncoded()
    {
        var url = MprisProtocol.ArtUrlFor("/music/Nine Inch Nails/Pretty Hate #1/cover.jpg");

        Assert.NotNull(url);
        Assert.StartsWith("file:///", url);
        Assert.DoesNotContain(" ", url);
        Assert.Contains("%20", url);
        Assert.Contains("%23", url);
    }

    // The key is left out altogether rather than carried empty: a client falls back sensibly for an absent
    // key, but tries to load an empty string.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("relative/cover.jpg")]
    public void NoUsableArtworkPath_MeansNoArtUrlAtAll(string? path)
        => Assert.Null(MprisProtocol.ArtUrlFor(path));

    // ── Playback status ──────────────────────────────────────────────────────────

    // Three fixed strings. A value the specification does not define is one every client mishandles
    // differently, so anything unknown falls to Stopped rather than being passed through.
    [Theory]
    [InlineData(PlayerState.Playing, "Playing")]
    [InlineData(PlayerState.Paused, "Paused")]
    [InlineData(PlayerState.NoMedia, "Stopped")]
    public void EachPlayerState_HasItsSpecifiedString(PlayerState state, string expected)
        => Assert.Equal(expected, MprisProtocol.PlaybackStatusFor(state));

    // ── The transport verbs ──────────────────────────────────────────────────────

    // PlayPause is the one worth naming: it is what a media key actually sends, and it maps to Toggle rather
    // than being resolved here, because only the receiving end knows the state at the moment it arrives.
    [Theory]
    [InlineData("Play", NowPlayingCommandKind.Play)]
    [InlineData("Pause", NowPlayingCommandKind.Pause)]
    [InlineData("PlayPause", NowPlayingCommandKind.Toggle)]
    [InlineData("Next", NowPlayingCommandKind.Next)]
    [InlineData("Previous", NowPlayingCommandKind.Previous)]
    [InlineData("Stop", NowPlayingCommandKind.Stop)]
    public void EachMember_MapsToItsCommand(string member, NowPlayingCommandKind expected)
    {
        Assert.True(MprisProtocol.TryMapMember(member, out var command));
        Assert.Equal(expected, command.Kind);
    }

    // Seek and SetPosition carry arguments, so they are read rather than mapped; OpenUri is answered but not
    // acted on. All three must miss here, or they would fire with a default position.
    [Theory]
    [InlineData("Seek")]
    [InlineData("SetPosition")]
    [InlineData("OpenUri")]
    [InlineData("Raise")]
    [InlineData("playpause")]
    [InlineData(null)]
    public void AnythingElse_IsNotATransportVerb(string? member)
        => Assert.False(MprisProtocol.TryMapMember(member, out _));
}
