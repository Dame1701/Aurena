// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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

    /// <summary>
    ///     Whether <see cref="Requested" />'s encoding and channel count are an offer rather than an
    ///     instruction — that is, whether the bus will carry the source in whatever shape the source is in.
    ///     <para>
    ///         False for the ordinary output, where everything is decoded into interleaved stereo float:
    ///         one shape for the mixer, the equaliser and the meter to work in, with mono widened and
    ///         anything larger folded down to reach it.
    ///     </para>
    ///     <para>
    ///         True for bit-perfect output, where the source's own width and channel count are the point.
    ///         A provider that sees this asks its decoder for nothing but interleaving and takes what it is
    ///         given, because every constraint it states is a conversion it has asked for.
    ///     </para>
    /// </summary>
    bool AcceptsSourceFormat { get; }
}
