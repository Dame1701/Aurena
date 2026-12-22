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

namespace Asap.Tests;

// End-to-end through Aurena's real wiring: build the ASAP agent via the registry (as the engine does) and
// pull PCM through the RetroPcmProvider BufferDirect pipeline — the same path SID uses. Runs against the
// committed fixtures, so it needs no local corpus. Mirrors AyAgentPipelineTests.
//   dotnet test --filter AsapAgentPipelineTests -l "console;verbosity=detailed"
public sealed class AsapAgentPipelineTests(ITestOutputHelper output)
{
    private const int SampleRate = 44100;

    // The registry builds NP agents through the shared worker factory, which the host normally initialises at
    // startup; do the same once here so CreateAgent works outside the running app.
    static AsapAgentPipelineTests()
    {
        NostalgicPlayerBootstrap.Initialize(new RetroFormatsSettings());
    }

    // Every fixture must render audible audio on BOTH output channels. A mono tune proves the BufferDirect
    // duplication path (sample copied to L and R); a dual-POKEY tune proves the stereo de-interleave. If the
    // mono path ever regresses to filling only the left, the mono fixture leaves the right channel dead silent
    // and this fails — which is the whole point of committing a mono fixture.
    [Theory]
    [InlineData(Fixtures.Mono)]
    [InlineData(Fixtures.Stereo)]
    [InlineData(Fixtures.MultiSong)]
    [InlineData(Fixtures.NativeRmt)]
    public void Registry_agent_renders_audible_stereo_pcm(string rel)
    {
        var path = Fixtures.Get(rel);

        var agent = new RetroAgentRegistry().CreateAgent(path);
        Assert.NotNull(agent);

        using var provider = new RetroPcmProvider(agent, path, 0);
        provider.StartRendering();

        long nonZeroLeft = 0;
        long nonZeroRight = 0;
        var frames = 0;
        var sw = Stopwatch.StartNew();

        // Pull ~2 s of audio, letting the background render thread keep the pre-buffer topped up.
        while (sw.Elapsed < TimeSpan.FromSeconds(5) && frames < SampleRate * 2)
        {
            var (data, _) = provider.FillBuffer();
            if (data.Length == 0)
            {
                Thread.Sleep(10);
                continue;
            }

            for (var i = 0; i + 3 < data.Length; i += 4)
            {
                if ((short)(data[i] | data[i + 1] << 8) != 0)
                {
                    nonZeroLeft++;
                }

                if ((short)(data[i + 2] | data[i + 3] << 8) != 0)
                {
                    nonZeroRight++;
                }

                frames++;
            }
        }

        output.WriteLine($"{rel}: frames={frames} nonZeroL={nonZeroLeft} nonZeroR={nonZeroRight}");

        Assert.True(frames > 0, "the pipeline produced no audio at all");
        Assert.True(nonZeroLeft > 0, "left channel is silent");
        Assert.True(nonZeroRight > 0, "right channel is silent (BufferDirect mono duplication regressed?)");
    }
}