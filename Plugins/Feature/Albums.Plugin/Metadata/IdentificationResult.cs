// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Metadata;

internal record IdentificationResult(MusicBrainzRecording? Recording, IdentificationStatus Status);

internal enum IdentificationStatus
{
    Matched,
    NoMatch,
    FingerprintFailed,
    FpcalcUnavailable
}
