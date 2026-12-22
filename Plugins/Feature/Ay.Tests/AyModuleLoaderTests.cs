// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Agent.Player.Ay;
using Xunit;
using Xunit.Abstractions;

namespace Ay.Tests;

// Loader coverage. The fixture tests run everywhere against the committed .ay files; the corpus survey is an
// opt-in sweep over the full local library (skips when absent), kept for local validation.
//   dotnet test --filter AyModuleLoaderTests -l "console;verbosity=detailed"
public sealed class AyModuleLoaderTests(ITestOutputHelper output)
{
    private const string CorpusRoot = "/Users/damien/Music/AY";

    [Fact]
    public void Every_fixture_parses_to_a_playable_module()
    {
        var failures = new List<string>();

        foreach (var file in Fixtures.All())
        {
            var bytes = File.ReadAllBytes(file);
            Assert.True(AyModuleLoader.IsAyFile(bytes), $"{Fixtures.Rel(file)}: not recognised as an .ay file");

            var module = AyModuleLoader.Load(bytes);
            Assert.NotEmpty(module.Songs);

            if (module.Songs[module.FirstSong].Blocks.Count == 0)
            {
                failures.Add($"{Fixtures.Rel(file)}: first song has no memory blocks");
            }
        }

        Assert.Empty(failures);
    }

    [Fact]
    public void Fixture_set_spans_both_machines_and_a_multi_song_file()
    {
        var modules = Fixtures.All()
            .Select(f => (rel: Fixtures.Rel(f).Replace('\\', '/'), module: AyModuleLoader.Load(File.ReadAllBytes(f))))
            .ToList();

        Assert.Contains(modules, x => x.rel.StartsWith("Spectrum/"));
        Assert.Contains(modules, x => x.rel.StartsWith("CPC/"));
        Assert.Contains(modules, x => x.module.Songs.Count > 1);
    }

    // Opt-in: parse the whole local library and report stats. Skips unless AURENA_AY_CORPUS=1.
    [CorpusRequiredFact]
    public void Corpus_survey()
    {
        if (!Directory.Exists(CorpusRoot))
        {
            output.WriteLine($"Corpus not present at {CorpusRoot} — skipping.");
            return;
        }

        var files = Directory.EnumerateFiles(CorpusRoot, "*.ay", SearchOption.AllDirectories)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var failures = new List<string>();
        int totalSongs = 0, notEmul = 0, multiSong = 0;

        foreach (var file in files)
        {
            var bytes = File.ReadAllBytes(file);
            if (!AyModuleLoader.IsAyFile(bytes))
            {
                notEmul++; // older non-EMUL "ZXAY" subtypes; count, don't fail
                continue;
            }

            try
            {
                var module = AyModuleLoader.Load(bytes);
                totalSongs += module.Songs.Count;
                if (module.Songs.Count > 1)
                {
                    multiSong++;
                }
            }
            catch (Exception ex)
            {
                failures.Add($"{Path.GetRelativePath(CorpusRoot, file)}: {ex.Message}");
            }
        }

        output.WriteLine($"Total .ay files    : {files.Count}");
        output.WriteLine($"Non-EMUL (skipped) : {notEmul}");
        output.WriteLine($"Total songs        : {totalSongs}  (multi-song files: {multiSong})");
        output.WriteLine($"Parse failures     : {failures.Count}");
        foreach (var f in failures.Take(40))
        {
            output.WriteLine(f);
        }

        Assert.Empty(failures);
    }
}