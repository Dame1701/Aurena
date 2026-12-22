// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Agent.Player.Ay;
using Polycode.NostalgicPlayer.Kit.Containers;
using Polycode.NostalgicPlayer.Kit.Streams;
using RetroFormats.Plugin.Engine;
using Xunit;
using Xunit.Abstractions;

namespace Ay.Tests;

// Exercises the NostalgicPlayer worker agent itself (Load / SubSongs / CalculateDuration) through a minimal
// in-memory settings factory, so the coverage travels with the Ay project without touching Aurena.
//   dotnet test --filter AyWorkerTests -l "console;verbosity=detailed"
public sealed class AyWorkerTests(ITestOutputHelper output)
{
    private static AgentResult Load(AyWorker worker, string file)
    {
        using var loader = new SimpleLoader(file);
        using var stream = loader.OpenFile();
        var fileInfo = new PlayerFileInfo(file, new ModuleStream(stream, false), loader);
        return worker.Load(fileInfo, out _);
    }

    [Fact]
    public void Unknown_length_song_reports_the_configured_default()
    {
        // Find a fixture whose first song declares no length (SongLength == 0) — a beeper tune, typically.
        var zeroLengthFile = Fixtures.All()
            .FirstOrDefault(f => AyModuleLoader.Load(File.ReadAllBytes(f)) is { } m && m.Songs[m.FirstSong].SongLength == 0);

        Assert.NotNull(zeroLengthFile); // the fixture set must include an unknown-length tune to exercise this

        var settings = new TestSettingsFactory();
        settings.GetSettings().SetIntEntry("Ay", "DefaultLengthSeconds", 90);

        var worker = new AyWorker(settings);
        Assert.Equal(AgentResult.Ok, Load(worker, zeroLengthFile));

        var first = worker.CalculateDuration()[0].TotalTime;
        output.WriteLine($"{Fixtures.Rel(zeroLengthFile)}: unknown-length duration = {first} (default 90s)");
        Assert.Equal(TimeSpan.FromSeconds(90), first);
    }

    [Fact]
    public void Multi_song_file_reports_all_subsongs()
    {
        var file = Fixtures.All()
            .FirstOrDefault(f => AyModuleLoader.Load(File.ReadAllBytes(f)).Songs.Count > 1);

        Assert.NotNull(file);
        var expected = AyModuleLoader.Load(File.ReadAllBytes(file)).Songs.Count;

        var worker = new AyWorker(new TestSettingsFactory());
        Assert.Equal(AgentResult.Ok, Load(worker, file));

        output.WriteLine($"{Fixtures.Rel(file)}: SubSongs={worker.SubSongs.Number} (loader said {expected}) " +
                         $"default={worker.SubSongs.DefaultStartSong}");

        Assert.Equal(expected, worker.SubSongs.Number);
    }
}