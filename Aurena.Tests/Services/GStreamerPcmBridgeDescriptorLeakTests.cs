// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using System.Text;
using Aurena.Tests.Core;
using Aurena.Audio.GStreamer;
using Aurena.Core.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Aurena.Audio.GStreamer.Native;
using Task = System.Threading.Tasks.Task;

using Aurena.Core;

namespace Aurena.Tests.Services;

// Every GStreamer pipeline owns a bus, and every bus owns a GstPoll — off Linux, a socketpair. A pipeline that
// is never released stays alive natively and keeps those two descriptors for the life of the process.
//
// That is not a slow bleed. GLib's g_poll falls back to select() on macOS, and select() cannot see a
// descriptor numbered at or above FD_SETSIZE (1024). Once the leak pushes descriptor numbers past that line,
// __darwin_check_fd_set_overflow raises os_fault_with_payload and GLib logs a warning on EVERY main-loop
// iteration. The loop thread then burns itself alive formatting log messages and never reaches
// g_main_context_dispatch — so bus messages (the spectrum element's levels among them) stop being delivered,
// the VU meter freezes, and audio carries on regardless because it runs on GStreamer's streaming threads.
//
// The failure is invisible to every guard we have: nothing throws, the loop is alive, the decay tick is alive,
// and GLib's flood goes to stderr, which for a Finder-launched .app bundle goes nowhere. The descriptor count
// is the only place it is observable before the damage is done — hence these tests. Environment-gated like the
// other real-GStreamer tests: no usable runtime here means skip, not fail.
//
// The count is the whole process's, so it runs alone.
[Collection(nameof(GStreamerPcmBridgeDescriptorLeakTests))]
public sealed class GStreamerPcmBridgeDescriptorLeakTests
{
    // Enough cycles that a two-descriptor-per-pipeline leak clears the noise floor by a wide margin.
    private const int Cycles = 20;
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(5);

    // The playback bridge is a singleton, so it only ever leaks once — but it is the clearest expression of
    // the rule, and the one a future pipeline is most likely to be copied from.
    [Fact]
    public void Disposing_a_bridge_releases_the_descriptors_it_opened()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        AssertNoDescriptorLeak(() => CreateBridge().Dispose(), Cycles, "bridges");
    }

    // The analysis pipelines are the ones that actually reach FD_SETSIZE: one is built and torn down per
    // track, so a library loudness sweep (tens of thousands of tracks) crosses 1024 descriptors after a few
    // hundred of them and takes bus dispatch — and with it the VU meter — down for the rest of the session.
    [Fact]
    public async Task Analysing_a_track_releases_the_descriptors_it_opened()
    {
        if (!GStreamerAvailable() || !GstElement.IsAvailable("rganalysis"))
        {
            return; // No usable GStreamer runtime / rganalysis here — skip.
        }

        var analyser = new GStreamerLoudnessAnalyser(
            new GStreamerRuntime(NullLogger<GStreamerRuntime>.Instance),
            NullLogger<GStreamerLoudnessAnalyser>.Instance);

        var path = Path.Combine(Path.GetTempPath(), $"aurena_fd_{Guid.NewGuid():N}.wav");
        WriteShortSineWav(path);
        try
        {
            // Analysis is async, so drive it to completion inside the measured action.
            AssertNoDescriptorLeak(
                () => analyser.AnalyseFileAsync(path, CancellationToken.None).GetAwaiter().GetResult(),
                Cycles,
                "analyses");
        }
        finally
        {
            File.Delete(path);
        }

        await Task.CompletedTask;
    }

    // Runs the operation enough times that a per-iteration descriptor leak is unmistakable, then asserts the
    // count came back. Deliberately does NOT force a collection first: the production symptom is a process
    // that never gets round to reclaiming these, so the release has to be deterministic.
    private static void AssertNoDescriptorLeak(Action operation, int cycles, string noun)
    {
        // The first few iterations pull in plugin dylibs, the registry and the audio-sink probe, which open
        // descriptors that legitimately stay open for the process. Let them settle before the baseline.
        for (var i = 0; i < 3; i++)
        {
            operation();
        }

        WaitForGioApplicationScan();

        var before = OpenDescriptors();

        for (var i = 0; i < cycles; i++)
        {
            operation();
        }

        var immediately = OpenDescriptors().Count;
        var after = OpenDescriptorsOnceSettled(before.Count);
        var leaked = after.Count - before.Count;
        var opened = after.Except(before).Select(fd => $"{fd.Key} -> {fd.Value}");

        Assert.True(
            leaked <= cycles / 4,
            $"{cycles} {noun} leaked {leaked} file descriptors ({before.Count} → {immediately}, {after.Count} after {SettleTime.TotalSeconds:0} s). Every pipeline and every "
            + "bus reference must be released — a leak here walks descriptor numbers past FD_SETSIZE and "
            + "starves the GLib main loop, which is what silently kills the VU meter."
            + $" Opened: {string.Join(", ", opened)}");
    }

    private static GStreamerPcmBridge CreateBridge()
    {
        var bus = new SyncBus();
        var equaliserController = new GStreamerEqualiserController(
            bus,
            new EqualiserSettings(),
            NullLogger<GStreamerEqualiserController>.Instance);

        return new GStreamerPcmBridge(
            PcmFormat.DefaultBus,
            fixedOutputRate: 0,
            bitPerfect: false,
            new SharedAudioSinkFactory(),
            equaliserController,
            bus,
            NullLogger<GStreamerPcmBridge>.Instance);
    }

    // On Windows, GIO's DllMain starts a background scan of every registered application, file association and
    // installed package. For several seconds it holds hundreds of registry key handles, then releases most of
    // them. GIO loads with the first plugin that links it (typefindfunctions, on the first analysis), so the
    // baseline would land in the middle of that scan. Asking GIO for a default handler blocks until it is done.
    private static void WaitForGioApplicationScan()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var handler = g_app_info_get_default_for_uri_scheme("aurena-handle-baseline");
        if (handler != 0)
        {
            g_object_unref(handler);
        }
    }

    [DllImport("gio-2.0-0.dll")]
    private static extern nint g_app_info_get_default_for_uri_scheme(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string scheme);

    [DllImport("gobject-2.0-0.dll")]
    private static extern void g_object_unref(nint instance);

    // The process's own open descriptors. Both platforms expose them as a directory listing; the enumeration
    // opens one descriptor of its own, but identically for both readings, so it cancels out.
    // The last pipelines' buses can still be referenced by their watch sources, which the GLib loop thread frees
    // on its next pass. Waiting for that is not forcing a collection: it is what the app gets for free, while a
    // real leak never comes back.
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

    // Descriptor number to what it points at, so a failure says what was left open: a socket, a pipe, a device.
    private static Dictionary<string, string> OpenDescriptors()
    {
        // Windows has no descriptor table to list. A bus's GstPoll holds a kernel event there, so a leaked
        // pipeline shows up in the process's handle count instead. Handles cannot be named from managed code,
        // so they are numbered: the count is what the assertion reads, and a failure then reports how many.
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

    private static bool GStreamerAvailable()
    {
        try
        {
            _ = new GStreamerRuntime(NullLogger<GStreamerRuntime>.Instance);
            return GstElement.IsAvailable("appsrc") && GstElement.IsAvailable("autoaudiosink");
        }
        catch
        {
            return false;
        }
    }

    // A fifth of a second of 440 Hz stereo — just enough for rganalysis to produce a result, short enough that
    // running it Cycles times stays quick.
    private static void WriteShortSineWav(string path)
    {
        const int sampleRate = 44100;
        const short channels = 2;
        const short bitsPerSample = 16;
        const double seconds = 0.2;

        var frames = (int)(sampleRate * seconds);
        var blockAlign = (short)(channels * bitsPerSample / 8);
        var dataSize = frames * blockAlign;

        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var w = new BinaryWriter(fs, Encoding.Default);
        w.Write("RIFF"u8.ToArray());
        w.Write(36 + dataSize);
        w.Write("WAVE"u8.ToArray());
        w.Write("fmt "u8.ToArray());
        w.Write(16);
        w.Write((short)1);
        w.Write(channels);
        w.Write(sampleRate);
        w.Write(sampleRate * channels * bitsPerSample / 8);
        w.Write(blockAlign);
        w.Write(bitsPerSample);
        w.Write("data"u8.ToArray());
        w.Write(dataSize);

        for (var i = 0; i < frames; i++)
        {
            var sample = (short)(Math.Sin(2 * Math.PI * 440.0 * i / sampleRate) * 0.5 * short.MaxValue);
            w.Write(sample);
            w.Write(sample);
        }
    }
}

[CollectionDefinition(nameof(GStreamerPcmBridgeDescriptorLeakTests), DisableParallelization = true)]
public sealed class GStreamerPcmBridgeDescriptorLeakCollection;
