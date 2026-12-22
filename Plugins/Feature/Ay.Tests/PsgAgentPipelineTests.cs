// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using RetroFormats.Plugin.Engine;
using RetroFormats.Plugin.Registry;
using RetroFormats.Plugin.Settings;
using Xunit;
using Xunit.Abstractions;

namespace Ay.Tests;

// End-to-end through Aurena's wiring for .psg: build the agent via the registry (as the engine does) and
// drive it through the real RetroPcmProvider BufferDirect pipeline, asserting audible PCM emerges — including
// after a seek, which for a register dump goes through ISilentSeek rather than render-and-discard.
//   dotnet test --filter PsgAgentPipelineTests -l "console;verbosity=detailed"
public sealed class PsgAgentPipelineTests(ITestOutputHelper output)
{
    private const string Fixture = "Spectrum/Games/ShortCircuit.psg";

    // The registry builds NP agents through the shared worker factory, which the host normally initialises
    // at startup; do the same once here so CreateAgent works outside the running app.
    static PsgAgentPipelineTests()
    {
        NostalgicPlayerBootstrap.Initialize(new RetroFormatsSettings());
    }

    [Fact]
    public void Registry_agent_plays_through_the_pipeline()
    {
        var path = Fixtures.Get(Fixture);
        var agent = new RetroAgentRegistry().CreateAgent(path);
        Assert.NotNull(agent);

        using var provider = new RetroPcmProvider(agent, path, 0);
        provider.StartRendering();

        Assert.True(provider.Duration > TimeSpan.FromMinutes(3), $"duration was {provider.Duration}");
        Assert.True(PullAudio(provider) > 0, "the pipeline produced silence");
    }

    [Fact]
    public void Seeking_through_the_pipeline_lands_at_the_target_and_keeps_playing()
    {
        var path = Fixtures.Get(Fixture);
        var agent = new RetroAgentRegistry().CreateAgent(path);
        Assert.NotNull(agent);

        using var provider = new RetroPcmProvider(agent, path, 0);
        provider.StartRendering();
        provider.WaitUntilPrimed();

        var target = TimeSpan.FromSeconds(120);
        provider.Seek(target);

        Assert.True(PullAudio(provider) > 0, "the pipeline produced silence after seeking");
        Assert.True(provider.TryGetPosition(out var position, out _));
        output.WriteLine($"sought to {target}, reported {position}");

        // A dump addresses frames directly, so the position should be the target rather than somewhere a
        // coarse snapshot grid happened to land.
        Assert.True(Math.Abs((position - target).TotalSeconds) < 2, $"position was {position}");
    }

    // Pulls up to ~2 s of audio, letting the background render thread keep the pre-buffer topped up, and
    // returns how many non-zero samples came out.
    private static long PullAudio(RetroPcmProvider provider)
    {
        long nonZero = 0;
        var totalSamples = 0;
        var sw = Stopwatch.StartNew();

        while (sw.Elapsed < TimeSpan.FromSeconds(5) && totalSamples < 44100 * 2)
        {
            var (data, _) = provider.FillBuffer();
            if (data.Length == 0)
            {
                Thread.Sleep(10);
                continue;
            }

            for (var i = 0; i + 1 < data.Length; i += 2)
            {
                if ((short)(data[i] | data[i + 1] << 8) != 0)
                {
                    nonZero++;
                }
            }

            totalSamples += data.Length / 2;
        }

        provider.StopRendering();
        return nonZero;
    }
}
