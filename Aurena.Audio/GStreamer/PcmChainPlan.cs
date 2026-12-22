// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Audio.GStreamer;

/// <summary>A filter the PCM chain can contain, in the order the chain contains them.</summary>
internal enum PcmStage
{
    Convert,
    Resample,
    EqualiserUpCaps,
    Equaliser,
    EqualiserDownResample,
    EqualiserDownCaps,
    Volume,
    OutputResample,
    OutputCaps
}

/// <summary>
///     Which filters sit between the appsrc and the sink. Pure, so the one thing that decides whether a
///     mode keeps its promise can be read — and tested — without a GStreamer runtime to build it against.
/// </summary>
internal static class PcmChainPlan
{
    // Every filter, in chain order. The ordering is load-bearing and lives here rather than at the call
    // site: the equaliser's down-conversion returns the stream to the bus rate before the fader, the VU
    // meter reads the pad in between the two (see GStreamerPcmBridge.AnalysisPad, which is positional and
    // depends on this order), and the output stage is last so a pinned rate is imposed once, after
    // everything else has worked at the file's own.
    private static readonly PcmStage[] FullChain =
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
    ];

    /// <summary>
    ///     The filters to link, for the mode the output is in, the elements this GStreamer build actually
    ///     has, and what the bus is carrying.
    ///     <para>
    ///         Bit-perfect links <i>nothing</i>. Not "every element left in passthrough": several of them
    ///         are passthrough in practice, and that is precisely the problem, because passthrough is a
    ///         property of the caps that happen to be negotiated rather than a promise the element makes.
    ///         An <c>audioconvert</c> upstream of an equaliser that only accepts float will quietly
    ///         convert a 24-bit stream and convert it back, and the chain that did it looks identical to
    ///         the one that did not.
    ///     </para>
    ///     <para>
    ///         The VU meter is not an exception to that, because it is no longer an element: it observes a
    ///         pad (see <c>VuAnalysisProbe</c>), which negotiates nothing and cannot write. The mode's
    ///         chain is therefore unconditionally empty, and the meter works in it for every format —
    ///         including the 24-bit-in-32 the old <c>spectrum</c> element could not read at all.
    ///     </para>
    ///     <para>
    ///         Membership follows the <i>mode</i> and the format, never the equaliser's current curve. A
    ///         flat curve could in principle leave the chain too, but re-linking means taking the pipeline
    ///         to NULL and back — an audible gap — and a curve crosses flat every time a slider is dragged
    ///         through zero. A deliberate change of mode is worth a gap; a slider is not.
    ///     </para>
    /// </summary>
    internal static IReadOnlyList<PcmStage> Between(bool bitPerfect, bool hasEqualiser)
    {
        if (bitPerfect)
        {
            return [];
        }

        return
        [
            .. FullChain.Where(stage => stage switch
            {
                PcmStage.EqualiserUpCaps or PcmStage.Equaliser
                    or PcmStage.EqualiserDownResample or PcmStage.EqualiserDownCaps => hasEqualiser,
                _ => true
            })
        ];
    }
}
