// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Streaming;

namespace Subsonic.Plugin.Tests;

// Pins the transcode-on-stream decision: when the embedded server should re-encode a track into the
// configured streaming profile versus serve the original file. Each branch is a property a client relies
// on — a download or a raw request must never be transcoded, and a track already in the target format must
// not be needlessly re-encoded (which would only lose quality).
public sealed class SubsonicStreamDecisionTests
{
    private static readonly Guid Mp3Id = Guid.NewGuid();
    private static readonly Guid OpusId = Guid.NewGuid();

    private static readonly StreamProfileInfo Mp3Profile = new(Mp3Id, "Portable MP3", "mp3", "audio/mpeg");
    private static readonly StreamProfileInfo OpusProfile = new(OpusId, "Opus", "opus", "audio/opus");

    private static readonly IReadOnlyList<StreamProfileInfo> Profiles = [Mp3Profile];
    private static readonly IReadOnlyList<StreamProfileInfo> BothProfiles = [Mp3Profile, OpusProfile];

    [Fact]
    public void Transcodes_WhenSourceFormatDiffersFromConfiguredProfile()
    {
        var result = SubsonicStreamDecision.ResolveTargetProfile(
            transcoderPresent: true, Mp3Id, formatQuery: null, "/music/song.flac", Profiles,
            sourceIsSynthesisedOnly: false);

        Assert.Equal(Mp3Profile, result);
    }

    [Fact]
    public void ServesOriginal_WhenNoTranscoderPresent()
    {
        var result = SubsonicStreamDecision.ResolveTargetProfile(
            transcoderPresent: false, Mp3Id, formatQuery: null, "/music/song.flac", Profiles,
            sourceIsSynthesisedOnly: false);

        Assert.Null(result);
    }

    [Fact]
    public void ServesOriginal_WhenTranscodingDisabled()
    {
        var result = SubsonicStreamDecision.ResolveTargetProfile(
            transcoderPresent: true, Guid.Empty, formatQuery: null, "/music/song.flac", Profiles,
            sourceIsSynthesisedOnly: false);

        Assert.Null(result);
    }

    [Theory]
    [InlineData("raw")]
    [InlineData("RAW")]
    public void ServesOriginal_WhenClientRequestsRaw(string format)
    {
        var result = SubsonicStreamDecision.ResolveTargetProfile(
            transcoderPresent: true, Mp3Id, format, "/music/song.flac", Profiles,
            sourceIsSynthesisedOnly: false);

        Assert.Null(result);
    }

    [Theory]
    [InlineData("raw")]
    [InlineData("RAW")]
    public void Transcodes_WhenClientRequestsRaw_ButSourceIsSynthesisedOnly(string format)
    {
        // A retro tune (SID/SAP/…) is synthesised in-process — no Subsonic client can decode its raw bytes,
        // so `format=raw` is meaningless for it. Some clients (Substreamer) send raw unconditionally; honouring
        // it would serve unplayable bytes. Override raw and transcode to the configured default instead.
        var result = SubsonicStreamDecision.ResolveTargetProfile(
            transcoderPresent: true, Mp3Id, format, "/music/tune.sid", Profiles,
            sourceIsSynthesisedOnly: true);

        Assert.Equal(Mp3Profile, result);
    }

    [Fact]
    public void ServesOriginal_WhenConfiguredProfileNoLongerExists()
    {
        var result = SubsonicStreamDecision.ResolveTargetProfile(
            transcoderPresent: true, Guid.NewGuid(), formatQuery: null, "/music/song.flac", Profiles,
            sourceIsSynthesisedOnly: false);

        Assert.Null(result);
    }

    [Theory]
    [InlineData("/music/song.mp3")]
    [InlineData("/music/song.MP3")]
    public void ServesOriginal_WhenSourceIsAlreadyTheTargetFormat(string path)
    {
        var result = SubsonicStreamDecision.ResolveTargetProfile(
            transcoderPresent: true, Mp3Id, formatQuery: null, path, Profiles,
            sourceIsSynthesisedOnly: false);

        Assert.Null(result);
    }

    // ── Honouring the client's explicit `format` request ───────────────────────────

    [Fact]
    public void HonoursClientFormat_OverridingTheConfiguredDefault_WhenAProfileProducesIt()
    {
        // Default is MP3, but the client asked for opus and the user has an opus profile — give them opus.
        var result = SubsonicStreamDecision.ResolveTargetProfile(
            transcoderPresent: true, Mp3Id, formatQuery: "opus", "/music/song.flac", BothProfiles,
            sourceIsSynthesisedOnly: false);

        Assert.Equal(OpusProfile, result);
    }

    [Theory]
    [InlineData("opus")]
    [InlineData("OPUS")]
    public void FallsBackToConfiguredDefault_WhenNoProfileProducesTheRequestedFormat(string format)
    {
        // The client asked for opus but only an MP3 profile exists — best-effort with the default.
        var result = SubsonicStreamDecision.ResolveTargetProfile(
            transcoderPresent: true, Mp3Id, format, "/music/song.flac", Profiles,
            sourceIsSynthesisedOnly: false);

        Assert.Equal(Mp3Profile, result);
    }

    [Fact]
    public void ServesOriginal_WhenClientRequestsTheFormatItAlreadyIs()
    {
        // Source is opus, client asks for opus, an opus profile exists — no needless re-encode.
        var result = SubsonicStreamDecision.ResolveTargetProfile(
            transcoderPresent: true, Mp3Id, formatQuery: "opus", "/music/song.opus", BothProfiles,
            sourceIsSynthesisedOnly: false);

        Assert.Null(result);
    }
}
