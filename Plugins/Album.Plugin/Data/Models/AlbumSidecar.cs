// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Album.Plugin.Data.Models;

internal class AlbumSidecar
{
    public string MbReleaseGroupId { get; set; } = string.Empty;
    public string MbReleaseId { get; set; } = string.Empty;
    public string ReleaseName { get; set; } = string.Empty;
    public string ArtistName { get; set; } = string.Empty;
    public string ReleaseDate { get; set; } = string.Empty;
    public string OriginalReleaseDate { get; set; } = string.Empty;
    public int TotalTracks { get; set; }
    public List<string> Genres { get; set; } = [];

    public AlbumSidecar Clone()
    {
        return new AlbumSidecar
        {
            MbReleaseGroupId = MbReleaseGroupId,
            MbReleaseId = MbReleaseId,
            ReleaseName = ReleaseName,
            ArtistName = ArtistName,
            ReleaseDate = ReleaseDate,
            OriginalReleaseDate = OriginalReleaseDate,
            TotalTracks = TotalTracks,
            Genres = [..Genres]
        };
    }
}