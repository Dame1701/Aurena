// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Streaming;

/// <summary>
///     A streaming/transcoding profile, described in neutral terms a consumer can act on without knowing how
///     the profile is stored or which format it encodes to. <paramref name="Suffix" /> is the produced file
///     extension without the dot (e.g. "mp3"); <paramref name="ContentType" /> is the MIME type to serve.
/// </summary>
public sealed record StreamProfileInfo(Guid Id, string Name, string Suffix, string ContentType);

/// <summary>
///     Transcodes a track's on-disk file into a chosen streaming format. The single cross-assembly seam that
///     lets a consumer (today the embedded Subsonic server) stream a track in a format the receiving client
///     can play, without naming the plugin that owns the encoders. Implemented by the audio-transformation
///     plugin over its existing encoder + encoding profiles; when that plugin is absent the seam is simply
///     unavailable, and the consumer falls back to serving the original file.
/// </summary>
public interface IStreamTranscoder
{
    /// <summary>
    ///     The transcode profiles a consumer may offer as a streaming format (a user's encoding profiles).
    ///     Used to populate a settings picker.
    /// </summary>
    Task<IReadOnlyList<StreamProfileInfo>> GetProfilesAsync();

    /// <summary>
    ///     Transcodes <paramref name="inputPath" /> into the format of <paramref name="profileId" /> and writes
    ///     it to <paramref name="output" /> <i>progressively</i> — each encoded buffer is pushed as it is
    ///     produced, so a consumer streaming over HTTP can begin playback after the first buffer rather than
    ///     waiting for the whole file. Input must be a decodable audio file; a source GStreamer can't decode —
    ///     a retro tune that must be synthesised — comes in as PCM via <see cref="TranscodePcmToStreamAsync" />.
    ///     <paramref name="maxBitRateKbps" /> caps the encoded bitrate (0 = the profile's own rate), honouring a
    ///     client that asked to stream within a bandwidth budget.
    /// </summary>
    Task TranscodeToStreamAsync(
        string inputPath, Guid profileId, Stream output, int maxBitRateKbps,
        CancellationToken cancellationToken);

    /// <summary>
    ///     Encodes raw interleaved 16-bit little-endian PCM (read from <paramref name="pcm" /> at
    ///     <paramref name="sampleRate" /> / <paramref name="channels" />) into the format of
    ///     <paramref name="profileId" />, written to <paramref name="output" /> <i>progressively</i> like
    ///     <see cref="TranscodeToStreamAsync" />. This is the entry point for sources GStreamer cannot decode
    ///     (retro tunes): the owning plugin synthesises PCM on demand into <paramref name="pcm" /> (see
    ///     <see cref="IDecodableSourceProvider" />), so the tune is encoded and streamed as it plays rather than
    ///     rendered whole first. <paramref name="maxBitRateKbps" /> caps the encoded bitrate (0 = the profile's
    ///     own rate), as in <see cref="TranscodeToStreamAsync" />.
    /// </summary>
    Task TranscodePcmToStreamAsync(
        Stream pcm, int sampleRate, int channels, Guid profileId, Stream output, int maxBitRateKbps,
        CancellationToken cancellationToken);
}