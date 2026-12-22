// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;

namespace Albums.Plugin.Metadata;

internal sealed class AlbumSidecarEditorViewModel : SidecarEditorViewModelBase
{
    private const string ReleaseNameField = "ReleaseName";
    private const string ArtistField = "Artist";
    private const string ReleaseDateField = "ReleaseDate";
    private const string OriginalReleaseDateField = "OriginalReleaseDate";
    private const string MbReleaseGroupIdField = "MbReleaseGroupId";
    private const string MbReleaseIdField = "MbReleaseId";
    private const string TotalTracksField = "TotalTracks";
    private const string GenresField = "Genres";
    private readonly Action<AlbumSidecar> _onSave;

    public AlbumSidecarEditorViewModel(
        AlbumSidecar? original,
        AlbumSidecar? proposed,
        Action<AlbumSidecar> onSave,
        Action navigateBack,
        IEditorDialogs dialogs)
        : base(Rows(original, proposed ?? original), navigateBack, dialogs)
    {
        _onSave = onSave;
    }

    private static SidecarFieldRowViewModel[] Rows(AlbumSidecar? orig, AlbumSidecar? prop)
        =>
        [
            new(ReleaseNameField, "Release Name", orig?.ReleaseName, prop?.ReleaseName),
            new(ArtistField, "Artist", orig?.ArtistName, prop?.ArtistName),
            new(ReleaseDateField, "Release Date", orig?.ReleaseDate, prop?.ReleaseDate),
            new(OriginalReleaseDateField, "Original Release Date",
                orig?.OriginalReleaseDate, prop?.OriginalReleaseDate),
            new(MbReleaseGroupIdField, "MusicBrainz Release Group ID",
                orig?.MbReleaseGroupId, prop?.MbReleaseGroupId),
            new(MbReleaseIdField, "MusicBrainz Release ID",
                orig?.MbReleaseId, prop?.MbReleaseId),
            new(TotalTracksField, "Total Tracks",
                orig?.TotalTracks > 0 ? orig.TotalTracks.ToString() : string.Empty,
                prop?.TotalTracks > 0 ? prop.TotalTracks.ToString() : string.Empty),
            new(GenresField, "Genres", GenresToString(orig?.Genres), GenresToString(prop?.Genres))
        ];

    protected override void Save()
    {
        _onSave(new AlbumSidecar
        {
            ReleaseName = GetField(ReleaseNameField),
            ArtistName = GetField(ArtistField),
            ReleaseDate = GetField(ReleaseDateField),
            OriginalReleaseDate = GetField(OriginalReleaseDateField),
            MbReleaseGroupId = GetField(MbReleaseGroupIdField),
            MbReleaseId = GetField(MbReleaseIdField),
            TotalTracks = int.TryParse(GetField(TotalTracksField), out var tt) ? tt : 0,
            Genres = ParseGenres(GetField(GenresField))
        });
    }
}
