// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Engine;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Albums.Plugin.Tests;

// The scan filter and the engine's routing key are two spellings of one claim — "the Albums plugin handles
// these extensions". They used to be two separate sets and had already drifted: Core carried `mp4` and the
// engine did not, so an .mp4 file was scanned into the library, imported as a track, and then had no engine
// to play it — RoutingMediaPlayerEngine fell back to the silent DummyMediaPlayerEngine.
public sealed class AlbumEngineExtensionsTests
{
    private readonly AlbumEngineContributor _contributor = new(
        Substitute.For<IAudioRuntime>(),
        Substitute.For<IPcmBusFormat>(),
        Substitute.For<IMemoryMessageBus>(),
        Substitute.For<ILoggerFactory>());

    // The formats added in audio-format Step 1. Each decodes in the bundled GStreamer — APE, Musepack and
    // 16-bit AIFF through gst-libav, WavPack and 24-bit AIFF through the `wavpack` and `aiff` plugins the
    // trim scripts keep — so supporting them is a matter of claiming the extension at both gates.
    [Theory]
    [InlineData("aiff")]
    [InlineData("aif")]
    [InlineData("wv")]
    [InlineData("ape")]
    [InlineData("mpc")]
    [InlineData("mpp")]
    // TTA joined later and by a different route: its decoder was already bundled, but TagLibSharp ships no
    // reader for it, so the extension could only be claimed once Albums.Plugin registered TrueAudioFile.
    [InlineData("tta")]
    public void ALosslessOrLossyFormatAddedInStepOne_IsBothScannedAndPlayable(string extension)
    {
        // Arrange & Act
        var isScanned = FileTypes.IsMusicFile($"track.{extension}");

        // Assert
        Assert.True(isScanned);
        Assert.Contains(extension, _contributor.Extensions);
    }

    // Two neighbours of the new formats are deliberately left out. A WavPack hybrid's correction file carries
    // the difference between the lossy core and the lossless original and is meaningless on its own, so
    // scanning it would import a phantom track. An `.aifc` file cannot be read at all: TagLib 2.3 registers no
    // handler for the extension and its AIFF reader rejects an AIFF-C body whatever the file is called, so
    // claiming it would only ever produce a scan error.
    [Theory]
    [InlineData("wvc")]
    [InlineData("aifc")]
    public void AnExtensionThatCouldOnlyImportBadly_IsNotScanned(string extension)
    {
        // Arrange & Act
        var isScanned = FileTypes.IsMusicFile($"track.{extension}");

        // Assert
        Assert.False(isScanned);
    }

    [Fact]
    public void EveryExtensionTheScanAccepts_HasAnEngineToPlayIt()
    {
        // Arrange
        var scannedExtensions = FileTypes.MusicExtensions;

        // Act
        var scannedButUnplayable = scannedExtensions
            .Where(ext => !_contributor.Extensions.Contains(ext))
            .ToArray();

        // Assert
        Assert.Empty(scannedButUnplayable);
    }

    [Fact]
    public void EveryExtensionTheEngineClaims_IsAcceptedByTheScan()
    {
        // Arrange
        var playableExtensions = _contributor.Extensions;

        // Act
        var playableButNeverImported = playableExtensions
            .Where(ext => !FileTypes.IsMusicFile($"track.{ext}"))
            .ToArray();

        // Assert
        Assert.Empty(playableButNeverImported);
    }
}
