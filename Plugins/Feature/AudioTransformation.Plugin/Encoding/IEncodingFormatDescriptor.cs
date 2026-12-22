// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.GStreamer.Native;

namespace AudioTransformation.Plugin.Encoding;

/// <summary>
///     Describes a single encoding format (MP3, FLAC, …).
///     Implement this interface and register the class in <see cref="RegisterPlugin" />.
/// </summary>
internal interface IEncodingFormatDescriptor
{
    /// <summary>Enum value used for persistence (database + <see cref="EncodingProfileItem.Format" />).</summary>
    EncodingFormat Format { get; }

    /// <summary>Human-readable label shown in the format selector, e.g. "MP3".</summary>
    string DisplayName { get; }

    /// <summary>File extension for ripped output files, without the dot, e.g. "mp3".</summary>
    string FileExtension { get; }

    // ── Progressive streaming ──────────────────────────────────────────────────

    /// <summary>
    ///     The file extension (without the dot) of the <i>streamable</i> variant. Defaults to
    ///     <see cref="FileExtension" /> — the file form of most formats already streams frame-by-frame. AAC
    ///     overrides it: its file form is an MP4/M4A container whose index is written last, so it can't stream;
    ///     the streamable variant is raw ADTS (<c>aac</c>).
    /// </summary>
    string StreamingFileExtension => FileExtension;

    /// <summary>
    ///     The MIME type of the <i>streamable</i> variant (<see cref="StreamingFileExtension" />), which a
    ///     streaming server reports to its client.
    /// </summary>
    string StreamingContentType { get; }

    // ── Settings ViewModel lifecycle ─────────────────────────────────────────

    /// <summary>Creates a new settings ViewModel populated with default values.</summary>
    IFormatSettingsViewModel CreateDefaultViewModel();

    /// <summary>Populates <paramref name="vm" /> from the JSON <paramref name="data" /> string.</summary>
    void PopulateViewModel(IFormatSettingsViewModel vm, string data);

    /// <summary>Serialises <paramref name="vm" /> back to a JSON string for persistence.</summary>
    string SerializeViewModel(IFormatSettingsViewModel vm);

    /// <summary>Returns the JSON default-settings string used when creating a new profile.</summary>
    string CreateDefaultData();

    // ── GStreamer encoder ─────────────────────────────────────────────────────

    /// <summary>
    ///     Builds and configures the GStreamer encoder element for this format,
    ///     applying the settings stored in <paramref name="data" />.
    /// </summary>
    GstElement BuildGStreamerEncoder(string data);

    /// <summary>
    ///     Builds the encoder for <i>progressive streaming</i> — framing that emits from the first buffer with
    ///     no end-of-file index, so an HTTP client can start playing immediately. Defaults to
    ///     <see cref="BuildGStreamerEncoder" /> (MP3/FLAC/Ogg already stream); AAC overrides it to emit ADTS
    ///     rather than MP4.
    /// </summary>
    GstElement BuildStreamingGStreamerEncoder(string data) => BuildGStreamerEncoder(data);

    /// <summary>
    ///     Returns <paramref name="data" /> with its target bitrate reduced to at most
    ///     <paramref name="maxBitRateKbps" /> kbps, for honouring a streaming client's <c>maxBitRate</c>. Only
    ///     bitrate-oriented modes are clamped — the hard ceiling the client asked for; quality/VBR modes and
    ///     lossless FLAC are left untouched, since their real rate is content-dependent and maxBitRate is
    ///     advisory. A cap of 0 (no limit) returns <paramref name="data" /> unchanged. Default: no-op (FLAC and
    ///     any future lossless format); MP3/Ogg/AAC override it. Applied only on the streaming path — a rip or
    ///     library export encodes at the profile's full quality.
    /// </summary>
    string ClampStreamingBitrate(string data, int maxBitRateKbps) => data;
}