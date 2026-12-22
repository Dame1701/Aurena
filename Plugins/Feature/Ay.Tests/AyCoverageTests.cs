// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
#if DEBUG
using Polycode.NostalgicPlayer.Agent.Player.Ay;
using Xunit;
using Xunit.Abstractions;

namespace Ay.Tests;

// Honest playback coverage over the full local library (opt-in): for a large sample per category, does the
// driver actually produce audio? Skips when the corpus is absent; heavy, so kept DEBUG-only.
public sealed class AyCoverageTests(ITestOutputHelper output)
{
    private const string CorpusRoot = "/Users/damien/Music/AY";
    private const int SampleRate = 44100;

    [CorpusRequiredTheory]
    [InlineData("Spectrum/Games")]
    [InlineData("Spectrum/Demos")]
    [InlineData("CPC/Games")]
    [InlineData("CPC/Demos")]
    public void Coverage(string category)
    {
        var dir = Path.Combine(CorpusRoot, category);
        if (!Directory.Exists(dir))
        {
            output.WriteLine("absent — skipping");
            return;
        }

        var files = Directory.EnumerateFiles(dir, "*.ay").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        var left = new short[SampleRate];
        var right = new short[SampleRate];
        int plays = 0, silent = 0;
        var silentExamples = new List<string>();

        foreach (var file in files)
        {
            AyModule module;
            try
            {
                module = AyModuleLoader.Load(File.ReadAllBytes(file));
            }
            catch
            {
                continue;
            }

            using var driver = new AyReplayDriver(module.Songs[module.FirstSong], SampleRate);
            var audible = false;
            for (var f = 0; f < 750 && !audible; f++) // 15 s — long enough to clear slow intros
            {
                var count = driver.RenderFrame(left, right);
                for (var i = 0; i < count; i++)
                {
                    if (left[i] != 0 || right[i] != 0)
                    {
                        audible = true;
                        break;
                    }
                }
            }

            if (audible)
            {
                plays++;
            }
            else
            {
                silent++;
                if (silentExamples.Count < 15)
                {
                    silentExamples.Add(Path.GetFileNameWithoutExtension(file));
                }
            }
        }

        var pct = files.Count == 0 ? 0 : 100.0 * plays / files.Count;
        output.WriteLine($"{category}: plays={plays}/{files.Count} ({pct:F0}%) silent={silent}");
        output.WriteLine($"  silent examples: {string.Join(", ", silentExamples)}");
    }
}

#endif