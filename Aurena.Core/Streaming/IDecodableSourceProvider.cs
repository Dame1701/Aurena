// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Streaming;

/// <summary>
///     A pull-based stream of raw interleaved 16-bit little-endian PCM for one track, together with the format
///     needed to describe it to an encoder. Reading <see cref="Pcm" /> synthesises the next chunk on demand, so
///     a consumer can encode/stream a tune progressively (as it plays) rather than rendering the whole thing
///     first. Disposing releases the underlying synthesiser.
/// </summary>
public sealed record PcmStream(int SampleRate, int Channels, Stream Pcm) : IAsyncDisposable
{
    public async ValueTask DisposeAsync()
    {
        await Pcm.DisposeAsync();
    }
}

/// <summary>
///     Turns a track that GStreamer cannot decode — a retro tune (SID/SAP/AY/…), which is a program synthesised
///     in-process by NostalgicPlayer, not encoded audio — into decodable PCM. The cross-assembly seam that lets
///     the streaming path play retro without the transcoding plugin and the retro plugin referencing each
///     other: RetroFormats implements it over its renderer, Subsonic consumes it, and each is keyed to a source
///     by <see cref="SourceId" /> (identity, not a domain type). It mirrors how the workflow splits
///     <c>retro-render → encode</c>; here the render feeds the encoder as a live PCM stream.
///     <para>
///         Optional: absent (the retro plugin isn't loaded, or a track's source has no provider), the consumer
///         falls back to serving the file as-is — absence removes the capability, not correctness.
///     </para>
/// </summary>
public interface IDecodableSourceProvider
{
    /// <summary>The source whose tracks this provider can synthesise — matched against a track's owning source.</summary>
    SourceId SourceId { get; }

    /// <summary>
    ///     Opens a <see cref="PcmStream" /> that synthesises <paramref name="trackId" /> on demand. Throws if the
    ///     track can't be resolved or has no known length to render to.
    /// </summary>
    Task<PcmStream> OpenPcmStreamAsync(string trackId, CancellationToken cancellationToken);
}