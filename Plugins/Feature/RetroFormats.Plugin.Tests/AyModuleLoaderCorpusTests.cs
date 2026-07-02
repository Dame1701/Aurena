// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Polycode.NostalgicPlayer.Agent.Player.Ay;
using Xunit.Abstractions;

namespace RetroFormats.Plugin.Tests;

// Validates the .ay/EMUL loader against Damien's local corpus (Spectrum + Amstrad CPC). Skips cleanly when
// the folder is absent so it never breaks CI; run locally with:
//   dotnet test --filter AyModuleLoaderCorpusTests -l "console;verbosity=detailed"
public sealed class AyModuleLoaderCorpusTests(ITestOutputHelper output)
{
    private const string CorpusRoot = "/Users/damien/Music/AY";

    [Fact]
    public void Every_ay_file_parses_and_report_stats()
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
        int totalSongs = 0, totalBlocks = 0, interruptZero = 0, initZero = 0, notEmul = 0, multiSong = 0;

        foreach (var file in files)
        {
            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(file);
            }
            catch (Exception ex)
            {
                failures.Add($"READ {Rel(file)}: {ex.Message}");
                continue;
            }

            if (!AyModuleLoader.IsAyFile(bytes))
            {
                notEmul++; // some .ay files use the older non-EMUL "ZXAY" subtypes; count, don't fail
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

                foreach (var song in module.Songs)
                {
                    totalBlocks += song.Blocks.Count;
                    if (song.InterruptAddress == 0)
                    {
                        interruptZero++;
                    }

                    if (song.Blocks.Count == 0)
                    {
                        initZero++;
                    }
                }
            }
            catch (Exception ex)
            {
                failures.Add($"{Rel(file)}: {ex.Message}");
            }
        }

        var emulCount = files.Count - notEmul;
        output.WriteLine($"Total .ay files      : {files.Count}");
        output.WriteLine($"EMUL subtype parsed  : {emulCount - failures.Count}/{emulCount}");
        output.WriteLine($"Non-EMUL (skipped)   : {notEmul}");
        output.WriteLine($"Parse failures       : {failures.Count}");
        output.WriteLine($"Total songs          : {totalSongs}  (multi-song files: {multiSong})");
        output.WriteLine($"Total memory blocks  : {totalBlocks}");
        output.WriteLine($"Songs w/ Interrupt==0: {interruptZero}  (need the standard 0x0038 handler)");
        output.WriteLine($"Songs w/ 0 blocks    : {initZero}  (should be zero)");

        if (failures.Count > 0)
        {
            output.WriteLine("");
            output.WriteLine("---- failures (first 40) ----");
            foreach (var f in failures.Take(40))
            {
                output.WriteLine(f);
            }
        }

        Assert.Empty(failures);
    }

    private static string Rel(string path) => Path.GetRelativePath(CorpusRoot, path);
}
