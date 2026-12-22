// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Engine;
using Aurena.Audio.GStreamer;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.Services;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ElementFactory = Gst.ElementFactory;

namespace Albums.Plugin.Tests;

// A file that cannot be played must say so and stop there. It used to do neither: the pipeline's error set
// the same "ended" flag a real end-of-track sets, so the engine reported a finish, the player advanced as if
// the track had played, and that advance's own load cleared the warning a moment after it appeared. The user
// saw a track skip past for no stated reason — or, with two bad files in a row, a position ticking in silence.
//
// The fixture is a file with a media extension and nothing decodable inside, so the failure is the same
// everywhere; a format-specific one would only fail on a machine that happens to lack that decoder.
// Environment-gated like the other real-GStreamer tests: no usable runtime means skip rather than fail.
public sealed class AlbumEngineFailureTests
{
    private readonly SyncBus _bus = new();

    [Fact]
    public void AFileThatCannotBePlayed_DoesNotReportAFinishedTrack()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        var path = WriteUndecodableFile();
        try
        {
            using var engine = CreateEngine();
            var finished = false;
            engine.PlaybackFinished += (_, _) => finished = true;

            engine.Load(TestData.Track(path));
            engine.Play();
            WaitFor(() => _bus.Published.OfType<PlaybackWarningEvent>()
                .Any(w => w.Kind != PlaybackWarningKind.None));

            // Pull as the bridge does. End-of-stream is only noticed while something is asking for samples,
            // so without this the finish never fires here and the test would pass for the wrong reason.
            Assert.NotNull(engine.Provider);
            engine.Provider.FillBuffer();

            Assert.False(finished, "a file that failed to play reported itself as a finished track");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void AFileThatCannotBePlayed_SaysSo()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        var path = WriteUndecodableFile();
        try
        {
            using var engine = CreateEngine();

            engine.Load(TestData.Track(path));
            engine.Play();
            WaitFor(() => _bus.Published.OfType<PlaybackWarningEvent>()
                .Any(w => w.Kind != PlaybackWarningKind.None));

            Assert.Contains(_bus.Published.OfType<PlaybackWarningEvent>(),
                w => w.Kind == PlaybackWarningKind.Failed);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ATrackWhoseFileIsGone_SaysSoWithoutOpeningAnything()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        // Arrange
        using var engine = CreateEngine();

        // Act
        engine.Load(TestData.Track(Path.Combine(Path.GetTempPath(), $"aurena_gone_{Guid.NewGuid():N}.flac")));

        // Assert
        Assert.Contains(_bus.Published.OfType<PlaybackWarningEvent>(),
            w => w.Kind == PlaybackWarningKind.FileMissing);
    }

    // A track the router preloads as the next one is only loaded, never played, until the fade is due. The
    // fade is declined unless that track's format is already known, so loading must preroll it.
    [Fact]
    public void ALoadedTrack_KnowsItsFormatBeforeItPlays()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        // Arrange
        var path = AlbumCrossfadeTests.ToneWav(440);
        try
        {
            using var engine = CreateEngine();

            // Act
            engine.Load(TestData.Track(path));
            var known = AlbumPcmProviderSourceFormatTests.WaitFor(
                () => engine.Provider?.Format.IsValid == true, TimeSpan.FromSeconds(5));

            // Assert
            Assert.True(known, "the loaded track still reports no format");
        }
        finally
        {
            File.Delete(path);
        }
    }

    private AlbumMediaPlayerEngine CreateEngine()
        => new(new TestBusFormat(), _bus,
            NullLogger<AlbumMediaPlayerEngine>.Instance);

    private static string WriteUndecodableFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"aurena_broken_{Guid.NewGuid():N}.flac");
        File.WriteAllBytes(path, "this is not audio, whatever the extension claims"u8.ToArray());
        return path;
    }

    private static void WaitFor(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline && !condition())
        {
            Thread.Sleep(25);
        }
    }

    private static bool GStreamerAvailable()
    {
        try
        {
            _ = new GStreamerRuntime(NullLogger<GStreamerRuntime>.Instance);
            return ElementFactory.Make("playbin", "probe") is not null;
        }
        catch
        {
            return false;
        }
    }

    private sealed class TestBusFormat : IPcmBusFormat
    {
        public PcmFormat Requested => PcmFormat.StereoFloat(44100);
        public bool AcceptsSourceFormat => false;
    }

    private static class TestData
    {
        public static ITrack Track(string filePath)
        {
            var track = Substitute.For<ITrack>();
            track.Id.Returns(TrackId.Generate());
            track.FilePath.Returns(filePath);
            track.Duration.Returns(TimeSpan.FromSeconds(30));
            return track;
        }
    }
}
