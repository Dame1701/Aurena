// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Album.Plugin.Data.Models;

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