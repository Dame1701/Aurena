// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Agent.Player.Ay;
using Xunit;

namespace Ay.Tests;

// The detector runs the tune's own Z80 until it touches an AY port, then reads which machine that access
// implies. The fixtures are filed by machine (TestData/CPC, TestData/Spectrum), so each is its own ground
// truth. CPC tunes always reach the AY through the PPI, so they detect definitively; a Spectrum tune
// detects Spectrum, and a pure-beeper Spectrum tune (no AY access at all) stays Unknown — but neither is
// ever mistaken for a CPC, which is the discrimination the feature relies on.
public class AyMachineDetectorTests
{
    public static IEnumerable<object[]> CpcFixtures()
        => Fixtures.InCategory("CPC").Select(p => new object[]
        {
            Fixtures.Rel(p)
        });

    public static IEnumerable<object[]> SpectrumFixtures()
        => Fixtures.InCategory("Spectrum").Select(p => new object[]
        {
            Fixtures.Rel(p)
        });

    [Theory]
    [MemberData(nameof(CpcFixtures))]
    public void Detects_CPC_tunes_as_Cpc(string relative)
    {
        var result = AyMachineDetector.Detect(File.ReadAllBytes(Fixtures.Get(relative)));

        Assert.Equal(AyTargetMachine.Cpc, result.Machine);
        // A CPC always reaches the AY through its PPI, so no subsong is ever a (Spectrum-only) beeper tune.
        Assert.All(result.BeeperBySubsong, isBeeper => Assert.False(isBeeper));
    }

    [Theory]
    [MemberData(nameof(SpectrumFixtures))]
    public void Never_mistakes_a_Spectrum_tune_for_a_CPC(string relative)
    {
        var result = AyMachineDetector.Detect(File.ReadAllBytes(Fixtures.Get(relative)));

        Assert.NotEqual(AyTargetMachine.Cpc, result.Machine);
    }

    // Athena and Arkanoid are pure ZX Spectrum 1-bit beeper tunes: every subsong's replay code only toggles
    // the ULA speaker and never writes an AY sound register. That is the distinction the beeper badge relies on.
    [Theory]
    [InlineData("Spectrum/Games/Athena.AY")]
    [InlineData("Spectrum/Games/Arkanoid.AY")]
    public void Detects_a_pure_beeper_tune_as_beeper(string relative)
    {
        var result = AyMachineDetector.Detect(File.ReadAllBytes(Fixtures.Get(relative)));

        Assert.NotEmpty(result.BeeperBySubsong);
        Assert.All(result.BeeperBySubsong, Assert.True);
    }

    // An all-AY tune (drives the sound chip on every subsong) must not flag any subsong beeper, even if it
    // also pokes the ULA port for the border.
    [Theory]
    [InlineData("Spectrum/Demos/2BY_OLEG.ay")]
    [InlineData("CPC/Games/Burnin'Rubber.ay")]
    public void Does_not_flag_an_AY_tune_as_beeper(string relative)
    {
        var result = AyMachineDetector.Detect(File.ReadAllBytes(Fixtures.Get(relative)));

        Assert.All(result.BeeperBySubsong, isBeeper => Assert.False(isBeeper));
    }

    // A single .ay can hold both AY and beeper tunes, so the verdict is per subsong, not per file. AndyCapp's
    // first subsong is AY and its second is beeper; 4SoccerSimulators opens with AY tunes then switches to
    // beeper. Each subsong is its own row/badge, so each must be classified independently.
    [Fact]
    public void Classifies_a_mixed_file_per_subsong()
    {
        var andyCapp = AyMachineDetector.Detect(File.ReadAllBytes(Fixtures.Get("Spectrum/Games/AndyCapp.ay")));
        Assert.False(andyCapp.IsBeeper(0)); // AY
        Assert.True(andyCapp.IsBeeper(1)); // beeper

        var soccer = AyMachineDetector.Detect(File.ReadAllBytes(Fixtures.Get("Spectrum/Games/4SoccerSimulators.AY")));
        Assert.False(soccer.IsBeeper(0)); // AY
        Assert.True(soccer.IsBeeper(14)); // beeper
    }

    [Fact]
    public void Returns_Unknown_for_data_that_is_not_an_ay_file()
    {
        var result = AyMachineDetector.Detect([0x00, 0x01, 0x02, 0x03]);

        Assert.Equal(AyTargetMachine.Unknown, result.Machine);
        Assert.Empty(result.BeeperBySubsong);
    }
}