// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;

namespace Albums.Plugin.MediaScan;

internal enum FileScanStatus
{
    Matched,
    LowConfidence,
    NoMatch,
    Failed
}

// Where an identified recording came from. Only a fingerprint (or a sidecar saved from one) identifies a
// recording; a tag search is a guess, and a sidecar's recording is as sure as the confidence it was saved with.
internal enum IdentificationSource
{
    Sidecar,
    TagSearch,
    Fingerprint
}

// The outcome of identifying one file. Source is null when nothing was identified.
internal record FileScanResult(
    string FilePath,
    string TagTitle,
    string TagArtist,
    MusicBrainzRecording? Recording,
    FileScanStatus Status,
    string? FailureReason = null,
    IdentificationSource? Source = null);
