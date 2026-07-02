// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Diagnostics;
using RetroFormats.Plugin.Engine;
using RetroFormats.Plugin.Registry;
using RetroFormats.Plugin.Settings;
using Xunit;
using Xunit.Abstractions;

namespace Ay.Tests;

// End-to-end through Aurena's wiring: build the agent via the registry (as the engine does) and drive it
// through the real RetroPcmProvider BufferDirect pipeline, asserting audible PCM emerges. Runs against the
// committed fixtures, so it needs no local corpus.
//   dotnet test --filter AyAgentPipelineTests -l "console;verbosity=detailed"
public sealed class AyAgentPipelineTests(ITestOutputHelper output)
{
    // The registry builds NP agents through the shared worker factory, which the host normally initialises
    // at startup; do the same once here so CreateAgent works outside the running app.
    static AyAgentPipelineTests() => NostalgicPlayerBootstrap.Initialize(new RetroFormatsSettings());

    [Theory]
    [InlineData("Spectrum/Demos/2BY_OLEG.ay")]
    [InlineData("CPC/Games/Burnin'Rubber.ay")]
    [InlineData("CPC/Demos/39kb shock intro.ay")]
    public void Registry_agent_plays_through_the_pipeline(string rel)
    {
        var path = Fixtures.Get(rel);
        var agent = new RetroAgentRegistry().CreateAgent(path);
        Assert.NotNull(agent);

        using var provider = new RetroPcmProvider(agent, path, subsongIndex: 0, sampleRate: 44100, channelCount: 2);
        provider.StartRendering();

        long nonZero = 0;
        var totalSamples = 0;
        var sw = Stopwatch.StartNew();

        // Pull ~2 s of audio, letting the background render thread keep the pre-buffer topped up.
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
                var sample = (short)(data[i] | (data[i + 1] << 8));
                if (sample != 0)
                {
                    nonZero++;
                }
            }

            totalSamples += data.Length / 2;
        }

        provider.StopRendering();
        output.WriteLine($"{rel}: pulledSamples={totalSamples} nonZero={nonZero}");
        Assert.True(nonZero > 0, $"{rel}: pipeline produced silence.");
    }
}
