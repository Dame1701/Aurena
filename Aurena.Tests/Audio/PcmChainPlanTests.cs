// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.GStreamer;

namespace Aurena.Tests.Audio;

// What the pipeline contains is the whole of what bit-perfect output promises, so it is worth reading
// without a GStreamer runtime to build it against. These pin the two things the plan is for: that the mode
// leaves nothing in the chain, and that it is the only thing that changes the ordinary one.
public class PcmChainPlanTests
{
    [Fact]
    public void BitPerfect_LinksNothingAtAll()
    {
        // Not "every element left in passthrough": passthrough is a property of the caps that happen to be
        // negotiated, not a promise an element makes. An audioconvert upstream of a float-only equaliser
        // will quietly convert a 24-bit stream and convert it back, and the chain that did looks exactly
        // like the chain that did not.
        //
        // Nothing is carved out for the VU meter either. It reads from a pad probe now, which negotiates
        // no caps and cannot write — so the meter costs the chain nothing and works for every format,
        // where the spectrum element it replaced had to leave for the widths it could not read.
        Assert.Empty(PcmChainPlan.Between(bitPerfect: true, hasEqualiser: true));
    }

    [Fact]
    public void TheOrdinaryChain_IsUnchangedByTheModeExisting()
    {
        // The safety property. Bit-perfect is new behaviour behind a setting; everybody who has not asked
        // for it must get exactly the chain they got before, in exactly that order.
        Assert.Equal(
            [
                PcmStage.Convert,
                PcmStage.Resample,
                PcmStage.EqualiserUpCaps,
                PcmStage.Equaliser,
                PcmStage.EqualiserDownResample,
                PcmStage.EqualiserDownCaps,
                PcmStage.Volume,
                PcmStage.OutputResample,
                PcmStage.OutputCaps
            ],
            PcmChainPlan.Between(bitPerfect: false, hasEqualiser: true));
    }

    [Fact]
    public void TheFader_FollowsTheEqualiserSoTheMeterCanSitBetweenThem()
    {
        // GStreamerPcmBridge.AnalysisPad puts the VU tap on the last pad before the fader, so this order
        // is what makes the bars follow the EQ curve and ignore the volume slider. A plan that moved the
        // fader up would move the meter with it, silently.
        var stages = PcmChainPlan.Between(bitPerfect: false, hasEqualiser: true);

        Assert.True(stages.ToList().IndexOf(PcmStage.Volume) > stages.ToList().IndexOf(PcmStage.Equaliser));
    }

    [Fact]
    public void NoEqualiser_TakesItsWholeBracketWithIt()
    {
        // The oversampling bracket exists to correct the equaliser. Left behind without one it would be a
        // capsfilter and a resample doing nothing but converting a rate up and back down again.
        var stages = PcmChainPlan.Between(bitPerfect: false, hasEqualiser: false);

        Assert.DoesNotContain(PcmStage.Equaliser, stages);
        Assert.DoesNotContain(PcmStage.EqualiserUpCaps, stages);
        Assert.DoesNotContain(PcmStage.EqualiserDownResample, stages);
        Assert.DoesNotContain(PcmStage.EqualiserDownCaps, stages);
        Assert.Contains(PcmStage.Volume, stages);
    }
}
