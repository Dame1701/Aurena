// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.Encoding;

// Persisted by value on EncodingProfileItem.Format, so members are only ever appended: inserting one would
// silently re-point every stored profile at a different format.
internal enum EncodingFormat
{
    Mp3,
    Flac,
    Ogg,
    Aac,
    Opus,
    Aiff,
    WavPack
}