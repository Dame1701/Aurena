// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Polycode.NostalgicPlayer.Agent.Player.Ay;
using Polycode.NostalgicPlayer.Kit.Containers;
using Polycode.NostalgicPlayer.Kit.Streams;
using RetroFormats.Plugin.Engine;
using RetroFormats.Plugin.Settings;
using Xunit.Abstractions;

namespace RetroFormats.Plugin.Tests;

// Guards the "beeper tune goes silent after ~1s" fix: a tune that declares no length must report a sensible
// (non-zero) duration, otherwise the host ends it immediately.
//   dotnet test --filter AyLengthTests -l "console;verbosity=detailed"
public sealed class AyLengthTests(ITestOutputHelper output)
{
    private const string CorpusRoot = "/Users/damien/Music/AY";

    [Fact]
    public void Unknown_length_song_reports_a_nonzero_duration()
    {
        if (!Directory.Exists(CorpusRoot))
        {
            output.WriteLine("corpus absent — skipping");
            return;
        }

        // Find a real tune whose first song declares no length (SongLength == 0).
        string? zeroLengthFile = null;
        foreach (var file in Directory.EnumerateFiles(CorpusRoot, "*.ay", SearchOption.AllDirectories))
        {
            var module = AyModuleLoader.Load(File.ReadAllBytes(file));
            if (module.Songs[module.FirstSong].SongLength == 0)
            {
                zeroLengthFile = file;
                break;
            }
        }

        if (zeroLengthFile == null)
        {
            output.WriteLine("no zero-length tune found in corpus — skipping");
            return;
        }

        // The configured default (here 90 s) must be what an unknown-length tune reports — proving the
        // setting flows through to the duration.
        var settings = new RetroFormatsSettings { DefaultAyLengthSeconds = 90 };
        var worker = new AyWorker(new AurenaSidSettingsFactory(settings));
        using var loader = new SimpleLoader(zeroLengthFile);
        using var stream = loader.OpenFile();
        var fileInfo = new PlayerFileInfo(zeroLengthFile, new ModuleStream(stream, false), loader);
        Assert.Equal(AgentResult.Ok, worker.Load(fileInfo, out _));

        var durations = worker.CalculateDuration();
        var first = durations[0].TotalTime;
        output.WriteLine($"{Path.GetFileName(zeroLengthFile)}: unknown-length duration = {first} (default 90s)");
        Assert.Equal(TimeSpan.FromSeconds(90), first);
    }
}
