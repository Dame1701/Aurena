// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Polycode.NostalgicPlayer.Agent.Player.Ay;
using Xunit;
using Xunit.Abstractions;

namespace Ay.Tests;

// Verifies the mix settings actually shape the driver's output: per-source volumes and AY stereo width.
//   dotnet test --filter AyMixSettingsTests -l "console;verbosity=detailed"
public sealed class AyMixSettingsTests(ITestOutputHelper output)
{
    private const int SampleRate = 44100;

    // Burnin'Rubber is a CPC tune (pure AY, no beeper); Arkanoid is a Spectrum beeper tune (no AY writes).
    private const string AyTune = "CPC/Games/Burnin'Rubber.ay";
    private const string BeeperTune = "Spectrum/Games/Arkanoid.AY";

    private static (long nonZero, int peak, long stereoDiff) Render(
        string rel, float ayVolume, float beeperVolume, float stereoSeparation)
    {
        var module = AyModuleLoader.Load(File.ReadAllBytes(Fixtures.Get(rel)));
        using var driver = new AyReplayDriver(
            module.Songs[module.FirstSong], SampleRate, ayVolume, beeperVolume, stereoSeparation);

        var left = new short[SampleRate];
        var right = new short[SampleRate];
        long nonZero = 0, stereoDiff = 0;
        var peak = 0;

        for (var f = 0; f < 200; f++)
        {
            var count = driver.RenderFrame(left, right);
            for (var i = 0; i < count; i++)
            {
                if (left[i] != 0 || right[i] != 0)
                {
                    nonZero++;
                }

                peak = Math.Max(peak, Math.Max(Math.Abs(left[i]), Math.Abs(right[i])));
                stereoDiff += Math.Abs(left[i] - right[i]);
            }
        }

        return (nonZero, peak, stereoDiff);
    }

    [Fact]
    public void Ay_volume_zero_silences_an_ay_tune()
    {
        var (nonZero, peak, _) = Render(AyTune, ayVolume: 0f, beeperVolume: 1f, stereoSeparation: 1f);
        output.WriteLine($"ayVolume=0: nonZero={nonZero} peak={peak}");
        Assert.Equal(0, nonZero);
    }

    [Fact]
    public void Ay_volume_scales_peak()
    {
        var full = Render(AyTune, 1f, 1f, 1f).peak;
        var half = Render(AyTune, 0.5f, 1f, 1f).peak;
        output.WriteLine($"peak full={full} half={half}");
        Assert.True(half < full, "Halving AY volume should lower the peak.");
        Assert.True(half > full / 3, "Half volume should be roughly half, not near-zero.");
    }

    [Fact]
    public void Stereo_separation_zero_is_mono()
    {
        // At separation 0 the two channels must be identical; at full separation the ABC panning differs.
        var mono = Render(AyTune, 1f, 1f, stereoSeparation: 0f).stereoDiff;
        var wide = Render(AyTune, 1f, 1f, stereoSeparation: 1f).stereoDiff;
        output.WriteLine($"stereoDiff mono={mono} wide={wide}");
        Assert.Equal(0, mono);
        Assert.True(wide > 0, "Full separation should produce a left/right difference.");
    }

    [Fact]
    public void Beeper_volume_zero_silences_a_beeper_tune()
    {
        var silent = Render(BeeperTune, 1f, beeperVolume: 0f, stereoSeparation: 1f).nonZero;
        var audible = Render(BeeperTune, 1f, beeperVolume: 1f, stereoSeparation: 1f).nonZero;
        output.WriteLine($"beeper nonZero silent={silent} audible={audible}");
        Assert.Equal(0, silent);
        Assert.True(audible > 0, "Beeper tune should sound at full beeper volume.");
    }
}
