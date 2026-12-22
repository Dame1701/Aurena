// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.Encoding;

internal interface IEncodingProfileService
{
    Task<List<EncodingProfileItem>> GetAllAsync();

    /// <summary>
    ///     The file extension (without the dot) that a profile's format produces, e.g. "flac". Lives here
    ///     rather than on the encoder because a <i>submitter</i> needs it — every destination path is computed
    ///     before the encode node runs — and submitters (CD rip, collection export) are outside the plugin
    ///     that owns the format descriptors.
    /// </summary>
    string FileExtensionFor(EncodingProfileItem profile);

    /// <summary>
    ///     The file extension (without the dot) of the profile's <i>streamable</i> variant — what the Subsonic
    ///     server serves when it transcodes on the fly. Same as <see cref="FileExtensionFor" /> for formats that
    ///     already stream; for AAC it's <c>aac</c> (ADTS) rather than <c>m4a</c> (MP4, whose index is written
    ///     last and so can't stream).
    /// </summary>
    string StreamingFileExtensionFor(EncodingProfileItem profile);

    /// <summary>The MIME type of the profile's streamable variant (see <see cref="StreamingFileExtensionFor" />).</summary>
    string StreamingContentTypeFor(EncodingProfileItem profile);

    /// <summary>The profile with this id, or null when it does not exist.</summary>
    Task<EncodingProfileItem?> FindAsync(Guid id);

    Task<EncodingProfileItem> AddAsync(string name, EncodingFormat format, string data);
    Task UpdateAsync(EncodingProfileItem item);
    Task DeleteAsync(Guid id);
}