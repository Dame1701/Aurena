// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Diagnostics;
using Polycode.NostalgicPlayer.Kit.Containers;
using Polycode.NostalgicPlayer.Kit.Streams;
using RetroFormats.Plugin.Engine;
using Polycode.NostalgicPlayer.Agent.Player.Ay;
using RetroFormats.Plugin.Registry;
using RetroFormats.Plugin.Settings;
using Xunit.Abstractions;

namespace RetroFormats.Plugin.Tests;

// End-to-end: build the agent through the registry (as the engine does) and drive it through the real
// RetroPcmProvider BufferDirect pipeline, asserting audible PCM emerges. Skips when the corpus is absent.
//   dotnet test --filter AyAgentPipelineTests -l "console;verbosity=detailed"
public sealed class AyAgentPipelineTests(ITestOutputHelper output)
{
    private const string CorpusRoot = "/Users/damien/Music/AY";

    // The registry builds NP agents through the shared worker factory, which the host normally initialises
    // at startup; do the same once here so CreateAgent works outside the running app.
    static AyAgentPipelineTests() => NostalgicPlayerBootstrap.Initialize(new RetroFormatsSettings());

    [Theory]
    [InlineData("Spectrum/Demos/2BY_OLEG.ay")]
    [InlineData("CPC/Games/Burnin'Rubber.ay")]
    [InlineData("CPC/Demos/39kb shock intro.ay")]
    public void Registry_agent_plays_through_the_pipeline(string rel)
    {
        var path = Path.Combine(CorpusRoot, rel);
        if (!File.Exists(path))
        {
            output.WriteLine("corpus absent — skipping");
            return;
        }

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

    [Fact]
    public void Multi_song_file_reports_all_subsongs()
    {
        // Find any multi-song .ay to confirm SubSongs surfaces the count the engine needs.
        if (!Directory.Exists(CorpusRoot))
        {
            output.WriteLine("corpus absent — skipping");
            return;
        }

        foreach (var file in Directory.EnumerateFiles(CorpusRoot, "*.ay", SearchOption.AllDirectories))
        {
            var expected = AyModuleLoader.Load(File.ReadAllBytes(file)).Songs.Count;
            if (expected <= 1)
            {
                continue;
            }

            // Load the agent the way the pipeline does before it reads SubSongs.
            var agent = new AyWorker(new AurenaSidSettingsFactory(new RetroFormatsSettings()));
            using var loader = new SimpleLoader(file);
            using var stream = loader.OpenFile();
            var fileInfo = new PlayerFileInfo(file, new ModuleStream(stream, false), loader);
            Assert.Equal(AgentResult.Ok, agent.Load(fileInfo, out _));

            output.WriteLine($"{Path.GetFileName(file)}: SubSongs={agent.SubSongs.Number} (loader said {expected}) " +
                             $"default={agent.SubSongs.DefaultStartSong}");
            Assert.Equal(expected, agent.SubSongs.Number);
            return;
        }

        output.WriteLine("no multi-song .ay found in corpus");
    }
}
