// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using TagLib;

namespace Albums.Plugin.Metadata.TrueAudio;

/// <summary>
///     A TTA (True Audio) stream header — the 22 bytes at the start of the audio, after any ID3v2 tag.
///     Everything the library needs to describe a <c>.tta</c> comes from here, because TTA stores the sample
///     count outright: the duration is exact rather than estimated from a bitrate, which is why a TTA file's
///     length in the library agrees with the decoder's to the sample.
///     <para>
///         Layout, little-endian throughout (TTA1 spec): <c>"TTA1"</c>, format (2), channels (2), bits per
///         sample (2), sample rate (4), sample count (4), CRC32 of the preceding 18 bytes (4).
///     </para>
/// </summary>
// Shaped to match TagLib's own TagLib.WavPack.StreamHeader — a struct carrying ILosslessAudioCodec, handed to
// a Properties instance with TimeSpan.Zero so the duration is read off the codec rather than guessed by
// TagLib. The sibling readers in that library are the template this whole type follows.
internal readonly struct TrueAudioStreamHeader : IAudioCodec, ILosslessAudioCodec
{
    /// <summary>Bytes of header this reads. The CRC32 is included but not verified — see the remarks below.</summary>
    public const int Size = 22;

    private static readonly ByteVector FileIdentifier = "TTA1";

    private readonly ushort channels;
    private readonly ushort bits;
    private readonly uint sampleRate;
    private readonly uint sampleCount;
    private readonly long streamLength;

    /// <param name="data">At least <see cref="Size" /> bytes, starting at the "TTA1" magic.</param>
    /// <param name="streamLength">Bytes of audio, used for the average bitrate.</param>
    /// <exception cref="CorruptFileException">
    ///     The block is short or does not start with "TTA1" — which is how a file that merely *claims* to be
    ///     TTA reports itself. The scan already treats a per-file TagLib failure as one failed file rather
    ///     than a failed album, so this is the right shape of complaint.
    /// </exception>
    // The trailing CRC32 is deliberately not checked: it guards the header against corruption, and a file
    // whose header CRC is wrong but whose fields are readable still decodes. Rejecting it here would refuse
    // a file GStreamer goes on to play, which is the one outcome worse than importing it.
    public TrueAudioStreamHeader(ByteVector? data, long streamLength)
    {
        ArgumentNullException.ThrowIfNull(data);

        if (data.Count < Size || !data.StartsWith(FileIdentifier))
        {
            throw new CorruptFileException("TTA stream header does not start with \"TTA1\".");
        }

        this.streamLength = streamLength;

        // The format field at offset 4 (1 = integer samples, 2 = float) is read past rather than kept: the
        // sample width below is what the library shows, and a float TTA would still decode.
        channels = data.Mid(6, 2).ToUShort(false);
        bits = data.Mid(8, 2).ToUShort(false);
        sampleRate = data.Mid(10, 4).ToUInt(false);
        sampleCount = data.Mid(14, 4).ToUInt(false);
    }

    /// <summary>Exact, from the stored sample count — not derived from the file size.</summary>
    public TimeSpan Duration => sampleRate > 0
        ? TimeSpan.FromSeconds(sampleCount / (double)sampleRate)
        : TimeSpan.Zero;

    public MediaTypes MediaTypes => MediaTypes.Audio;

    public string Description => "TTA (True Audio) Lossless Audio";

    public int AudioBitrate => Duration > TimeSpan.Zero
        ? (int)(streamLength * 8L / Duration.TotalSeconds / 1000)
        : 0;

    public int AudioSampleRate => (int)sampleRate;

    public int AudioChannels => channels;

    /// <summary>8, 16 or 24 — a real property of the file, since TTA is lossless.</summary>
    public int BitsPerSample => bits;
}
