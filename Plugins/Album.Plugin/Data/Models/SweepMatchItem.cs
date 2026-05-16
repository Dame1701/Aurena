// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Album.Plugin.Data.Models;

public record SweepMatchItem(
    string MbReleaseGroupId,
    string ReleaseName,
    string ArtistName,
    ReleaseGroupPrimaryType PrimaryType,
    IReadOnlyList<ReleaseGroupSecondaryType> SecondaryTypes,
    string FirstReleaseDate,
    int ExpectedTrackCount,
    IReadOnlyList<AlbumTrack> Tracks,
    DateTime DateAdded,
    IReadOnlyList<string> Genres,
    uint FallbackYear = 0)
{
    public double Confidence => ExpectedTrackCount > 0
        ? Math.Min(1.0, Tracks.Count / (double)ExpectedTrackCount)
        : 0;

    public int Year => FirstReleaseDate.Length >= 4 && int.TryParse(FirstReleaseDate[..4], out var y)
        ? y
        : (int)FallbackYear;

    public bool IsCompilation => SecondaryTypes.Contains(ReleaseGroupSecondaryType.Compilation);
}