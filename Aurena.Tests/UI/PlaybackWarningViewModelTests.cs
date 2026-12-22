// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.UI;
using Aurena.UI.Common;

namespace Aurena.Tests.UI;

// The transport banner is the only place a silently-failing track explains itself. It covered one reason —
// no engine registered for the extension — and a *missing decoder* fell through it: GStreamer knew exactly
// what was absent ("Wavpack decoder") and the user got "Internal data stream error", with the real reason
// only in the log.
public sealed class PlaybackWarningViewModelTests
{
    private readonly SyncBus _bus = new();

    [Fact]
    public void AMissingDecoder_NamesWhatIsMissing()
    {
        // Arrange
        using var warning = new PlaybackWarningViewModel(_bus, new ImmediateDispatcher());

        // Act
        _bus.Publish(new PlaybackWarningEvent(PlaybackWarningKind.MissingDecoder, "Wavpack decoder"));

        // Assert
        Assert.True(warning.IsVisible);
        Assert.NotNull(warning.Warning);
        Assert.Contains("WAVPACK DECODER", warning.Warning);
    }

    [Fact]
    public void AnUnregisteredType_NamesTheExtension()
    {
        // Arrange
        using var warning = new PlaybackWarningViewModel(_bus, new ImmediateDispatcher());

        // Act
        _bus.Publish(new PlaybackWarningEvent(PlaybackWarningKind.NoEngine, "sid"));

        // Assert
        Assert.True(warning.IsVisible);
        Assert.NotNull(warning.Warning);
        Assert.Contains(".SID", warning.Warning);
    }

    // A track that simply won't play must still say so. Stopping on it without a word is the same problem
    // as skipping past it without one: the user is left guessing whether the file or the app is at fault.
    [Fact]
    public void ATrackThatCouldNotBePlayed_SaysSoWithoutBlamingTheInstall()
    {
        // Arrange
        using var warning = new PlaybackWarningViewModel(_bus, new ImmediateDispatcher());

        // Act
        _bus.Publish(new PlaybackWarningEvent(PlaybackWarningKind.Failed, string.Empty));

        // Assert
        Assert.True(warning.IsVisible);
        Assert.NotNull(warning.Warning);
        Assert.Contains("COULD NOT BE PLAYED", warning.Warning);
        Assert.DoesNotContain("MISSING", warning.Warning);
    }

    // The library can outlast the files it lists — moved, renamed, or on a drive that isn't mounted. Nothing
    // is ever opened in that case, so no decoding failure is reported and the track just refuses to start.
    [Fact]
    public void ATrackWhoseFileIsGone_SaysTheFileIsMissing()
    {
        // Arrange
        using var warning = new PlaybackWarningViewModel(_bus, new ImmediateDispatcher());

        // Act
        _bus.Publish(new PlaybackWarningEvent(PlaybackWarningKind.FileMissing, string.Empty));

        // Assert
        Assert.True(warning.IsVisible);
        Assert.NotNull(warning.Warning);
        Assert.Contains("FILE", warning.Warning);
        Assert.Contains("MISSING", warning.Warning);
    }

    [Fact]
    public void ATrackThatPlays_ClearsWhateverWasShowing()
    {
        // Arrange
        using var warning = new PlaybackWarningViewModel(_bus, new ImmediateDispatcher());
        _bus.Publish(new PlaybackWarningEvent(PlaybackWarningKind.MissingDecoder, "Wavpack decoder"));

        // Act
        _bus.Publish(new PlaybackWarningEvent(PlaybackWarningKind.None, string.Empty));

        // Assert
        Assert.False(warning.IsVisible);
        Assert.Null(warning.Warning);
    }
}
