// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.GStreamer;
using Aurena.Audio.GStreamer.Native;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Services;

// Both classes that touch mpg123's rank share one collection, so they never run side by side.
internal static class Mp3DecoderRank
{
    internal const string Collection = "mp3 decoder rank";
}

// The proof that the mpg123 hardening holds under the exact load that crashed it: many threads each
// creating an mp3 decoder at the same moment.
//
// libmpg123 probes the CPU's NEON support for every decoder it creates, through one global jump buffer and
// a process-wide SIGILL handler. On ARM, creating mpg123audiodec on three or more threads at once crashes
// the process (SIGBUS on Apple silicon). x86-64 probes with CPUID, which has no such race, so the ARM Linux
// CI leg (the Raspberry Pi 5's CPU family) is where this test earns its keep off the Mac.
//
// A crash here kills the test host, so "passes" means the process survived. Returns early (green) where
// GStreamer, or any mp3 decoder besides mpg123, is missing.
//
// It builds the decoder element directly rather than a decodebin graph: a graph spreads the creations out
// (typefind, linking) and 2400 of them never hit the race on a Mac, while elements made in step do.
[Collection(Mp3DecoderRank.Collection)]
public sealed class Mp3DecoderConcurrencyTests
{
    private const int Threads = 8;
    private const int PerThread = 300;

    [Fact]
    public async Task Decoders_chosen_for_mp3_survive_being_created_on_many_threads_at_once()
    {
        if (!Available())
        {
            return;
        }

        var alternatives = Mp3DecoderHardening.FindMp3Decoders()
            .Where(name => name != Mp3DecoderHardening.Mpg123FactoryName)
            .ToList();
        if (alternatives.Count == 0)
        {
            return; // mpg123 is the only mp3 decoder here, so the gate keeps it (covered by the unit tests).
        }

        var restore = Mp3DecoderHardening.RankOf(Mp3DecoderHardening.Mpg123FactoryName);
        try
        {
            // Arrange
            Mp3DecoderHardening.Apply(NullLogger.Instance, featureRankOverride: null);
            var chosen = TopRankedMp3Decoder();
            using var barrier = new Barrier(Threads);

            // Act: the same shape that crashed it -- create the decoder and bring it up, all threads in step.
            var workers = Enumerable.Range(0, Threads)
                .Select(_ => Task.Factory.StartNew(() => CreateRepeatedly(chosen, barrier), TaskCreationOptions.LongRunning))
                .ToArray();
            await Task.WhenAll(workers);

            // Assert: reaching here at all is the point, since the crash takes the test host down with it.
            Assert.NotEqual(Mp3DecoderHardening.Mpg123FactoryName, chosen);
            Assert.Empty(workers.SelectMany(worker => worker.Result));
        }
        finally
        {
            if (restore is { } rank)
            {
                Mp3DecoderHardening.SetRank(Mp3DecoderHardening.Mpg123FactoryName, rank);
            }
        }
    }

    // The decoder decodebin would try first: the highest-ranked factory that accepts mp3. Ties are left to
    // GStreamer, so any of the tied names would do for this test.
    private static string TopRankedMp3Decoder()
    {
        using var caps = GstCaps.Parse("audio/mpeg, mpegversion=(int)1, layer=(int)3");
        string? best = null;
        uint bestRank = 0;
        foreach (var factory in GstElementFactory.List((1UL << 0) | (1UL << 50), 1))
        {
            using (factory)
            {
                if (factory.CanSinkAnyCaps(caps) && factory.Rank > bestRank)
                {
                    best = factory.Name;
                    bestRank = factory.Rank;
                }
            }
        }

        return best ?? throw new InvalidOperationException("No mp3 decoder has a rank above none");
    }

    private static List<string> CreateRepeatedly(string factory, Barrier barrier)
    {
        var failures = new List<string>();
        for (var i = 0; i < PerThread; i++)
        {
            barrier.SignalAndWait();
            using var decoder = GstElement.Make(factory);
            if (decoder is null)
            {
                failures.Add($"{factory} could not be created");
                continue;
            }

            var result = decoder.SetState(GstState.Paused);
            decoder.SetState(GstState.Null);
            if (result == GstStateChangeReturn.Failure)
            {
                failures.Add($"{factory} would not start");
            }
        }

        return failures;
    }

    private static bool Available()
    {
        try
        {
            GstNative.Init();
            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or GstException)
        {
            return false;
        }
    }
}
