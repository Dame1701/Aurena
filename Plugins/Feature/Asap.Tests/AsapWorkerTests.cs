// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Agent.Player.Asap;
using Polycode.NostalgicPlayer.Kit.Containers;
using Polycode.NostalgicPlayer.Kit.Streams;
using RetroFormats.Plugin.Engine;
using Xunit;
using Xunit.Abstractions;

namespace Asap.Tests;

// Exercises the worker agent itself (Load / SubSongs / CalculateDuration) against the committed POKEY
// fixtures, the way AyWorkerTests does for .ay. Runs everywhere — no local corpus needed.
//   dotnet test --filter AsapWorkerTests -l "console;verbosity=detailed"
public sealed class AsapWorkerTests(ITestOutputHelper output)
{
    private static AsapWorker Load(TestSettingsFactory settings, string file)
    {
        var worker = new AsapWorker(settings);
        using var loader = new SimpleLoader(file);
        using var stream = loader.OpenFile();
        var fileInfo = new PlayerFileInfo(file, new ModuleStream(stream, false), loader);
        Assert.Equal(AgentResult.Ok, worker.Load(fileInfo, out _));
        return worker;
    }

    public static IEnumerable<object[]> AllFixtures()
        => Fixtures.All().Select(f => new object[]
        {
            Fixtures.Rel(f)
        });

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Load_reports_subsongs_and_a_duration_per_song(string rel)
    {
        var worker = Load(new TestSettingsFactory(), Fixtures.Get(rel));

        var subSongs = worker.SubSongs;
        var durations = worker.CalculateDuration();

        output.WriteLine($"{rel}: title='{worker.Title}' author='{worker.Author}' " +
                         $"channels={worker.ModuleChannelCount} subsongs={subSongs.Number} default={subSongs.DefaultStartSong}");

        Assert.True(subSongs.Number >= 1, "a loaded tune has at least one subsong");
        Assert.InRange(subSongs.DefaultStartSong, 0, subSongs.Number - 1);
        Assert.Equal(subSongs.Number, durations.Length); // one duration entry per subsong
        Assert.All(durations, d => Assert.True(d.TotalTime > TimeSpan.Zero, "every subsong reports a positive length"));

        // POKEY tunes are mono; a dual-POKEY (stereo) tune reports two. The worker clamps to this range so a
        // malformed header can't produce a channel count the de-interleave loop isn't written for.
        Assert.InRange(worker.ModuleChannelCount, 1, 2);
    }

    // Pins the two channel modes explicitly, so a regression that collapses stereo to mono (or vice-versa) is
    // caught by name rather than only by the render tests.
    [Theory]
    [InlineData(Fixtures.Mono, 1)]
    [InlineData(Fixtures.Stereo, 2)]
    public void Channel_count_matches_the_tunes_POKEY_configuration(string rel, int expectedChannels)
    {
        var worker = Load(new TestSettingsFactory(), Fixtures.Get(rel));

        Assert.Equal(expectedChannels, worker.ModuleChannelCount);
    }

    [Fact]
    public void Multi_song_fixture_reports_all_its_subsongs()
    {
        var worker = Load(new TestSettingsFactory(), Fixtures.Get(Fixtures.MultiSong));

        Assert.True(worker.SubSongs.Number > 1, "the multi-song fixture must declare more than one subsong");
    }

    // A tune that declares no length falls back to the host's DefaultLengthSeconds. We can't assume any single
    // fixture is unknown-length, so we load each under two different defaults: any subsong that *moves* with
    // the default is an unknown-length song (proving the wiring); any that doesn't is a known-length song and
    // must be identical across both loads. Every song must satisfy exactly one of those — nothing in between.
    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Unknown_length_subsongs_follow_the_configured_default(string rel)
    {
        var file = Fixtures.Get(rel);

        var shortDefault = TimeSpan.FromSeconds(37);
        var longDefault = TimeSpan.FromSeconds(211);

        var withShort = Durations(file, (int)shortDefault.TotalSeconds);
        var withLong = Durations(file, (int)longDefault.TotalSeconds);
        Assert.Equal(withShort.Length, withLong.Length);

        var unknownLengthCount = 0;
        for (var i = 0; i < withShort.Length; i++)
        {
            var followsDefault = withShort[i] == shortDefault && withLong[i] == longDefault;
            if (followsDefault)
            {
                unknownLengthCount++;
                continue;
            }

            // Known-length song: the declared duration is independent of the default, so both loads agree.
            Assert.Equal(withShort[i], withLong[i]);
        }

        output.WriteLine($"{rel}: {unknownLengthCount}/{withShort.Length} subsongs are unknown-length (use default)");
    }

    private static TimeSpan[] Durations(string file, int defaultSeconds)
    {
        var settings = new TestSettingsFactory();
        settings.GetSettings().SetIntEntry("Asap", "DefaultLengthSeconds", defaultSeconds);
        return Load(settings, file).CalculateDuration().Select(d => d.TotalTime).ToArray();
    }
}