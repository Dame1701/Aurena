// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Polycode.NostalgicPlayer.Agent.Player.Ay;
using Xunit.Abstractions;

namespace RetroFormats.Plugin.Tests;

// Drives real .ay files through the Z80 + chip pipeline and asserts audible PCM emerges. Skips when the
// corpus is absent. Run locally with:
//   dotnet test --filter AyReplayDriverSmokeTests -l "console;verbosity=detailed"
public sealed class AyReplayDriverSmokeTests(ITestOutputHelper output)
{
    private const string CorpusRoot = "/Users/damien/Music/AY";
    private const int SampleRate = 44100;
    private const int FramesToRender = 250; // ~5 seconds at 50 Hz

    // Minimum fraction of sampled files expected to produce audio. CPC rips here are essentially all AY.
    // Spectrum now covers both AY and beeper (port 0xFE) tunes; the remaining silent tail is the "dead" class
    // (rips whose code spins waiting on absent input), so the bar allows for a small long tail.
    public static IEnumerable<object[]> Categories()
    {
        yield return ["Spectrum/Demos", 0.9];
        yield return ["Spectrum/Games", 0.8];
        yield return ["CPC/Demos", 0.9];
        yield return ["CPC/Games", 0.9];
    }

    [Theory]
    [MemberData(nameof(Categories))]
    public void Most_files_in_category_produce_audio(string category, double minAudibleFraction)
    {
        var dir = Path.Combine(CorpusRoot, category);
        if (!Directory.Exists(dir))
        {
            output.WriteLine($"Corpus not present ({dir}) — skipping.");
            return;
        }

        var files = Directory.EnumerateFiles(dir, "*.ay")
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .Take(20)
            .ToList();

        var left = new short[SampleRate];
        var right = new short[SampleRate];
        var audible = 0;

        foreach (var file in files)
        {
            var module = AyModuleLoader.Load(File.ReadAllBytes(file));
            using var driver = new AyReplayDriver(module.Songs[module.FirstSong], SampleRate);

            var nonZero = false;
            for (var frame = 0; frame < FramesToRender && !nonZero; frame++)
            {
                var count = driver.RenderFrame(left, right);
                for (var i = 0; i < count; i++)
                {
                    if (left[i] != 0 || right[i] != 0)
                    {
                        nonZero = true;
                        break;
                    }
                }
            }

            if (nonZero)
            {
                audible++;
            }
        }

        var fraction = (double)audible / files.Count;
        output.WriteLine($"{category}: {audible}/{files.Count} audible ({fraction:P0}), need {minAudibleFraction:P0}");
        Assert.True(fraction >= minAudibleFraction, $"{category}: only {fraction:P0} audible.");
    }

    [Fact]
    public void Corpus_wide_audio_survey()
    {
        if (!Directory.Exists(CorpusRoot))
        {
            output.WriteLine($"Corpus not present at {CorpusRoot} — skipping.");
            return;
        }

        foreach (var category in new[] { "Spectrum/Demos", "Spectrum/Games", "CPC/Demos", "CPC/Games" })
        {
            var dir = Path.Combine(CorpusRoot, category);
            if (!Directory.Exists(dir))
            {
                continue;
            }

            var files = Directory.EnumerateFiles(dir, "*.ay")
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .Take(40)
                .ToList();

            var silent = 0;
            var errored = 0;
            var left = new short[SampleRate];
            var right = new short[SampleRate];

            foreach (var file in files)
            {
                try
                {
                    var module = AyModuleLoader.Load(File.ReadAllBytes(file));
                    using var driver = new AyReplayDriver(module.Songs[module.FirstSong], SampleRate);
                    long nonZero = 0;
                    for (var frame = 0; frame < 100; frame++)
                    {
                        var count = driver.RenderFrame(left, right);
                        for (var i = 0; i < count; i++)
                        {
                            if (left[i] != 0 || right[i] != 0)
                            {
                                nonZero++;
                            }
                        }
                    }

                    if (nonZero == 0)
                    {
                        silent++;
                    }
                }
                catch (Exception ex)
                {
                    errored++;
                    output.WriteLine($"  ERROR {category}/{Path.GetFileName(file)}: {ex.GetType().Name}: {ex.Message}");
                }
            }

            output.WriteLine($"{category}: {files.Count} sampled — silent={silent}, errored={errored}");
        }
    }
}
