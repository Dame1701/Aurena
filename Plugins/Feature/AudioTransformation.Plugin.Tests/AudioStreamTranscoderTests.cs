// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Encoding;
using Aurena.Core.Streaming;
using NSubstitute;

namespace AudioTransformation.Plugin.Tests;

// AudioStreamTranscoder is the plugin's implementation of the Core IStreamTranscoder seam the Subsonic
// server consumes. These pin the two things it owns: describing profiles in neutral terms (suffix +
// content-type) and routing a transcode to the shared encoder with the profile the id names.
public sealed class AudioStreamTranscoderTests
{
    private readonly IAudioEncoder _encoder = Substitute.For<IAudioEncoder>();
    private readonly IEncodingProfileService _profiles = Substitute.For<IEncodingProfileService>();

    private AudioStreamTranscoder CreateSut() => new(_profiles, _encoder);

    [Fact]
    public async Task GetProfilesAsync_MapsEachProfileToItsSuffixAndContentType()
    {
        var mp3 = new EncodingProfileItem
        {
            Id = Guid.NewGuid(),
            Name = "Portable",
            Format = EncodingFormat.Mp3
        };
        var aac = new EncodingProfileItem
        {
            Id = Guid.NewGuid(),
            Name = "Apple",
            Format = EncodingFormat.Aac
        };
        _profiles.GetAllAsync().Returns([mp3, aac]);
        // The streaming suffix, not the file suffix: AAC streams as ADTS (aac), not M4A.
        _profiles.StreamingFileExtensionFor(mp3).Returns("mp3");
        _profiles.StreamingFileExtensionFor(aac).Returns("aac");
        _profiles.StreamingContentTypeFor(mp3).Returns("audio/mpeg");
        _profiles.StreamingContentTypeFor(aac).Returns("audio/aac");

        var result = await CreateSut().GetProfilesAsync();

        Assert.Collection(
            result,
            p => Assert.Equal(new StreamProfileInfo(mp3.Id, "Portable", "mp3", "audio/mpeg"), p),
            p => Assert.Equal(new StreamProfileInfo(aac.Id, "Apple", "aac", "audio/aac"), p));
    }

    [Fact]
    public async Task TranscodeToStreamAsync_EncodesWithTheProfileMatchingTheId()
    {
        var target = new EncodingProfileItem
        {
            Id = Guid.NewGuid(),
            Name = "Portable",
            Format = EncodingFormat.Mp3
        };
        _profiles.FindAsync(target.Id).Returns(target);
        using var output = new MemoryStream();

        await CreateSut().TranscodeToStreamAsync("/in.flac", target.Id, output, 0, CancellationToken.None);

        await _encoder.Received(1).EncodeToStreamAsync(
            "/in.flac", output, target, 0, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TranscodeToStreamAsync_PassesTheBitrateCapThrough()
    {
        var target = new EncodingProfileItem
        {
            Id = Guid.NewGuid(),
            Name = "Portable",
            Format = EncodingFormat.Mp3
        };
        _profiles.FindAsync(target.Id).Returns(target);
        using var output = new MemoryStream();

        await CreateSut().TranscodeToStreamAsync("/in.flac", target.Id, output, 128, CancellationToken.None);

        await _encoder.Received(1).EncodeToStreamAsync(
            "/in.flac", output, target, 128, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TranscodeToStreamAsync_ThrowsWhenTheProfileIdIsUnknown()
    {
        _profiles.FindAsync(Arg.Any<Guid>()).Returns((EncodingProfileItem?)null);
        using var output = new MemoryStream();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateSut().TranscodeToStreamAsync(
                "/in.flac", Guid.NewGuid(), output, 0, CancellationToken.None));
    }
}