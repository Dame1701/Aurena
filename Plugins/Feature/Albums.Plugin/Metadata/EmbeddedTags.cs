// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Albums.Plugin.Metadata;

// What a media file's own tags say, translated out of TagLib so nothing past the reader sees a
// TagLib.File. Absent text is an empty string and absent numbers are zero, so consumers never test for null.
// Loudness is the free measurement the tags carry (ReplayGain, else Sound Check), null when they carry none.
internal sealed record EmbeddedTags(
    string Title,
    string Artist,
    string Album,
    uint Year,
    uint TrackNumber,
    uint DiscNumber,
    string MbRecordingId,
    IReadOnlyList<string> Genres,
    TimeSpan Duration,
    Loudness? Loudness)
{
    public static readonly EmbeddedTags Empty = new(
        string.Empty, string.Empty, string.Empty, 0, 0, 0, string.Empty, [], TimeSpan.Zero, null);
}
