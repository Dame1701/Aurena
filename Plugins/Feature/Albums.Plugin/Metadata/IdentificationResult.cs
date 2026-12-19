// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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
