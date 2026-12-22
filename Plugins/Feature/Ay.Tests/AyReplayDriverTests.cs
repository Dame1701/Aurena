// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Agent.Player.Ay;
using Xunit;
using Xunit.Abstractions;

namespace Ay.Tests;

// Drives every committed fixture through the Z80 + chip pipeline and asserts audible PCM emerges. The
// fixtures are curated to be playable, so any silence is a regression rather than a "dead rip".
//   dotnet test --filter AyReplayDriverTests -l "console;verbosity=detailed"
public sealed class AyReplayDriverTests(ITestOutputHelper output)
{
    private const int SampleRate = 44100;
    private const int MaxFrames = 750; // 15 s at 50 Hz — long enough to clear slow (decrunch) intros.

    [Fact]
    public void Every_fixture_produces_audio()
    {
        var left = new short[SampleRate];
        var right = new short[SampleRate];
        var silent = new List<string>();
        var total = 0;

        foreach (var file in Fixtures.All())
        {
            total++;
            var module = AyModuleLoader.Load(File.ReadAllBytes(file));
            using var driver = new AyReplayDriver(module.Songs[module.FirstSong], SampleRate);

            if (!ProducesAudio(driver, left, right))
            {
                silent.Add(Fixtures.Rel(file));
            }
        }

        output.WriteLine($"audible {total - silent.Count}/{total}");
        Assert.True(silent.Count == 0, $"silent fixtures: {string.Join(", ", silent)}");
    }

    // A fault (an exception swallowed by the driver) freezes the CPU for the rest of the tune, so it must
    // stay silent afterwards — the failure mode that once masqueraded as "produces audio" when a tune only
    // blipped before faulting. No fixture should fault.
    [Fact]
    public void No_fixture_faults_during_playback()
    {
        var left = new short[SampleRate];
        var right = new short[SampleRate];
        var faulted = new List<string>();

        foreach (var file in Fixtures.All())
        {
            var module = AyModuleLoader.Load(File.ReadAllBytes(file));
            using var driver = new AyReplayDriver(module.Songs[module.FirstSong], SampleRate);

            for (var frame = 0; frame < MaxFrames; frame++)
            {
                driver.RenderFrame(left, right);
            }

            if (driver.Faulted)
            {
                faulted.Add($"{Fixtures.Rel(file)} [{driver.LastFault}]");
            }
        }

        Assert.True(faulted.Count == 0, $"faulted fixtures: {string.Join("; ", faulted)}");
    }

    private static bool ProducesAudio(AyReplayDriver driver, short[] left, short[] right)
    {
        for (var frame = 0; frame < MaxFrames; frame++)
        {
            var count = driver.RenderFrame(left, right);
            for (var i = 0; i < count; i++)
            {
                if (left[i] != 0 || right[i] != 0)
                {
                    return true;
                }
            }
        }

        return false;
    }
}