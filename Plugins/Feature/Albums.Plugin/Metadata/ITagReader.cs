// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Metadata;

// The one place a media file's embedded tags are read. The scan, track identification and the album
// baseline all go through it, so they agree on how a file is opened and what "the artist" means.
internal interface ITagReader
{
    // Throws TimeoutException when the file does not answer in time (a stalled network mount), and
    // OperationCanceledException when <paramref name="ct" /> is cancelled. A file TagLib cannot parse throws.
    Task<EmbeddedTags> ReadAsync(string filePath, CancellationToken ct = default);
}
