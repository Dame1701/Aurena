// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Metadata;

internal record ReleaseCandidate(
    string MbReleaseId,
    string ReleaseName,
    string ArtistName,
    int TrackNumber,
    int DiscNumber,
    int TotalTracks,
    string ReleaseDate,
    string Status,
    string Country,
    string MbReleaseGroupId,
    ReleaseGroupPrimaryType ReleaseGroupPrimaryType,
    IReadOnlyList<ReleaseGroupSecondaryType> ReleaseGroupSecondaryTypes,
    string ReleaseGroupFirstReleaseDate);