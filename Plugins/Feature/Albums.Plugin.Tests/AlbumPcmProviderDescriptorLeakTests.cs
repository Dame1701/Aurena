// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Engine;
using Aurena.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace Albums.Plugin.Tests;

// One provider is built and torn down per track, so a provider that leaves its playbin alive leaks the two
// descriptors behind its bus on every track change. A long listening session then walks descriptor numbers past
// FD_SETSIZE, which starves the GLib loop and freezes the VU meter (see GstObjectTeardown). Environment-gated like
// the other real-GStreamer tests.
//
// The count is the whole process's, so it runs alone: tests running beside it load assemblies and open sockets of
// their own, which measured as up to 18 descriptors of noise in the Linux container.
[Collection(nameof(AlbumPcmProviderDescriptorLeakTests))]
public sealed class AlbumPcmProviderDescriptorLeakTests
{
    private const int TrackChanges = 20;
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(5);

    [Fact]
    public void Changing_track_releases_the_descriptors_the_previous_track_opened()
    {
        // Arrange
        if (!AlbumPcmProviderSourceFormatTests.GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        var path = Path.Combine(Path.GetTempPath(), $"aurena_fd_{Guid.NewGuid():N}.wav");
        WavFixture.Write(path, duration: TimeSpan.FromMilliseconds(300));
        try
        {
            // The first tracks load plugins and the registry, which stay open for the process.
            for (var i = 0; i < 3; i++)
            {
                PlayOneTrack(path);
            }

            var before = OpenDescriptors();

            // Act
            for (var i = 0; i < TrackChanges; i++)
            {
                PlayOneTrack(path);
            }

            var after = OpenDescriptorsOnceSettled(before.Count);

            // Assert
            var leaked = after.Count - before.Count;
            var opened = after.Except(before).Select(fd => $"{fd.Key} -> {fd.Value}");
            Assert.True(leaked <= TrackChanges / 4,
                $"{TrackChanges} track changes leaked {leaked} descriptors ({before.Count} -> {after.Count}). "
                + $"Opened: {string.Join(", ", opened)}");
        }
        finally
        {
            File.Delete(path);
        }
    }

    // Prerolled, so the pipeline has posted the state changes whose messages hold it, as a real track would.
    private static void PlayOneTrack(string path)
    {
        using var provider = new AlbumPcmProvider(
            path, TimeSpan.FromMilliseconds(300), PcmFormat.StereoFloat(44100), sourceFormat: false,
            NullLogger.Instance);
        var prerolled = false;
        provider.SourceFormatResolved += _ => prerolled = true;
        provider.Pause();
        AlbumPcmProviderSourceFormatTests.WaitFor(() => prerolled, TimeSpan.FromSeconds(5));
    }

    // The last pipelines' buses can still be held by watch sources the GLib loop frees on its next pass.
    private static Dictionary<string, string> OpenDescriptorsOnceSettled(int baseline)
    {
        var deadline = DateTime.UtcNow + SettleTime;
        var open = OpenDescriptors();
        while (open.Count > baseline && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(50);
            open = OpenDescriptors();
        }

        return open;
    }

    // Windows has no descriptor table to list; a bus's GstPoll holds a kernel event there, so the handle count
    // stands in for it.
    private static Dictionary<string, string> OpenDescriptors()
    {
        if (OperatingSystem.IsWindows())
        {
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            return Enumerable.Range(0, process.HandleCount).ToDictionary(i => $"handle {i}", _ => "handle");
        }

        var path = OperatingSystem.IsMacOS() ? "/dev/fd" : "/proc/self/fd";
        return Directory.EnumerateFileSystemEntries(path).ToDictionary(fd => Path.GetFileName(fd), LinkTarget);
    }

    private static string LinkTarget(string descriptor)
    {
        try
        {
            return new FileInfo(descriptor).LinkTarget ?? "?";
        }
        catch (IOException)
        {
            return "closed while listing";
        }
    }
}

[CollectionDefinition(nameof(AlbumPcmProviderDescriptorLeakTests), DisableParallelization = true)]
public sealed class AlbumPcmProviderDescriptorLeakCollection;
