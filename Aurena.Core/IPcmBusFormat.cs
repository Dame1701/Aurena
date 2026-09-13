// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Aurena.Core;

/// <summary>
///     What shape a provider should decode or render its audio in. Read by every engine when it builds a
///     provider, so the decision lives in one place instead of each engine carrying its own constants.
///     <para>
///         Implemented by the PCM bridge, which is also the thing that has to run at the format — a provider
///         handing over bytes the bus is not configured for is silent until the bridge catches up (see
///         <see cref="IPcmSampleProvider.Format" />), so both sides reading one description is what keeps
///         that window short.
///     </para>
/// </summary>
public interface IPcmBusFormat
{
    /// <summary>
    ///     The format to ask a new provider for. Its encoding and channel count are binding — the bus carries
    ///     interleaved stereo float and everything is converted to it.
    ///     <para>
    ///         Its rate is an offer, not an instruction, and which it is depends on the source. A source with
    ///         a rate of its own — a decoder — keeps it, and the bus follows it there: resampling is the only
    ///         step in the chain that discards information a file actually carries, so it is done once, at
    ///         the end, and only when the user has pinned the output. A source with no rate of its own — a
    ///         synthesiser rendering on demand — has nothing to keep and renders at this rate, which is the
    ///         pinned output rate when there is one, so it lands there without a conversion at all.
    ///     </para>
    /// </summary>
    PcmFormat Requested { get; }
}
