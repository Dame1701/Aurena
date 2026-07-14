// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
        var machine = AyMachineDetector.Detect(File.ReadAllBytes(Fixtures.Get(relative)));

        Assert.Equal(AyTargetMachine.Cpc, machine);
    }

    [Theory]
    [MemberData(nameof(SpectrumFixtures))]
    public void Never_mistakes_a_Spectrum_tune_for_a_CPC(string relative)
    {
        var machine = AyMachineDetector.Detect(File.ReadAllBytes(Fixtures.Get(relative)));

        Assert.NotEqual(AyTargetMachine.Cpc, machine);
    }

    [Fact]
    public void Returns_Unknown_for_data_that_is_not_an_ay_file()
    {
        Assert.Equal(AyTargetMachine.Unknown, AyMachineDetector.Detect([0x00, 0x01, 0x02, 0x03]));
    }
}