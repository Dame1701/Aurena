// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core;

/// <summary>
///     What the playing track <i>is</i>, before the pipeline touches it — the other end of the arrow from
///     <see cref="PcmFormat" />, which describes what the bus carries it in.
///     <para>
///         Deliberately not a <see cref="PcmFormat" />: by the time audio reaches the bus it has already been
///         converted to the bus's interleaved stereo float, so a provider's own <c>Format</c> can never answer
///         "16-bit FLAC at 44.1 kHz". Only the thing that opened the file knows that, so each engine reports
///         it (see <c>PlayingSourceFormatChangedEvent</c>) rather than it being derived downstream.
///     </para>
///     <para>
///         Every field is optional in the sense that a source may genuinely not have one, and zero means
///         "this source has no such property" rather than "unknown": a lossy codec is not quantised to a bit
///         depth, and a synthesised source (a SID tune, a tracker module) has no native rate at all — it is
///         rendered at whatever rate it is asked for. A display shows what is there and says nothing about
///         the rest.
///     </para>
/// </summary>
public readonly record struct AudioSourceFormat(string Codec, int SampleRate, int BitDepth, int ChannelCount)
{
    /// <summary>
    ///     A source rendered on demand at the rate the bus asks for (synthesis: SID, tracker modules), so it
    ///     has no rate of its own to compare the output against.
    /// </summary>
    public static AudioSourceFormat Synthesised(string codec, int channelCount)
        => new(codec, 0, 0, channelCount);

    public override string ToString()
        => $"{Codec} {(SampleRate > 0 ? $"{SampleRate} Hz " : "")}{(BitDepth > 0 ? $"{BitDepth}-bit " : "")}"
           + $"{ChannelCount} ch";
}
