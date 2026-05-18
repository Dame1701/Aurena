// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Linq;
using System.Windows.Input;
using Album.Plugin.Data.Models;
using Album.Plugin.Tracks;
using ReactiveUI;

namespace Album.Plugin.Metadata;

public class AlbumSidecarEditorViewModel : ReactiveObject
{
    private readonly Action _navigateBack;
    private readonly Action<AlbumSidecar> _onSave;

    public AlbumSidecarEditorViewModel(
        AlbumSidecar? original,
        AlbumSidecar? proposed,
        Action<AlbumSidecar> onSave,
        Action navigateBack)
    {
        _onSave = onSave;
        _navigateBack = navigateBack;

        var orig = original;
        var prop = proposed ?? original;

        Fields =
        [
            new TrackSidecarFieldRowViewModel("Release Name", orig?.ReleaseName, prop?.ReleaseName),
            new TrackSidecarFieldRowViewModel("Artist", orig?.ArtistName, prop?.ArtistName),
            new TrackSidecarFieldRowViewModel("Release Date", orig?.ReleaseDate, prop?.ReleaseDate),
            new TrackSidecarFieldRowViewModel("Original Release Date", orig?.OriginalReleaseDate,
                prop?.OriginalReleaseDate),
            new TrackSidecarFieldRowViewModel("MusicBrainz Release Group ID", orig?.MbReleaseGroupId,
                prop?.MbReleaseGroupId),
            new TrackSidecarFieldRowViewModel("MusicBrainz Release ID", orig?.MbReleaseId, prop?.MbReleaseId),
            new TrackSidecarFieldRowViewModel("Total Tracks",
                orig?.TotalTracks > 0 ? orig.TotalTracks.ToString() : string.Empty,
                prop?.TotalTracks > 0 ? prop.TotalTracks.ToString() : string.Empty),
            new TrackSidecarFieldRowViewModel("Genres",
                GenresToString(orig?.Genres),
                GenresToString(prop?.Genres))
        ];

        Fields.Select(f => f.WhenAnyValue(x => x.ProposedValue))
            .Merge()
            .Subscribe(_ => this.RaisePropertyChanged(nameof(HasChanges)));

        SaveCommand = ReactiveCommand.Create(Save);
        BackCommand = ReactiveCommand.CreateFromTask(GoBackAsync);
    }

    public IReadOnlyList<TrackSidecarFieldRowViewModel> Fields { get; }

    public ICommand SaveCommand { get; }
    public ICommand BackCommand { get; }

    public bool HasChanges => Fields.Any(f => f.ProposedValue != f.CurrentValue);

    private bool HasEdits => Fields.Any(f => f.IsDirty);

    private void Save()
    {
        var sidecar = new AlbumSidecar
        {
            ReleaseName = GetField("Release Name"),
            ArtistName = GetField("Artist"),
            ReleaseDate = GetField("Release Date"),
            OriginalReleaseDate = GetField("Original Release Date"),
            MbReleaseGroupId = GetField("MusicBrainz Release Group ID"),
            MbReleaseId = GetField("MusicBrainz Release ID"),
            TotalTracks = int.TryParse(GetField("Total Tracks"), out var tt) ? tt : 0,
            Genres = ParseGenres(GetField("Genres"))
        };

        _onSave(sidecar);
        _navigateBack();
    }

    private async Task GoBackAsync()
    {
        if (HasEdits)
        {
            var leave = await UnsavedChangesDialog.ShowAsync();
            if (!leave)
            {
                return;
            }
        }

        _navigateBack();
    }

    private string GetField(string name)
    {
        return Fields.FirstOrDefault(f => f.FieldName == name)?.ProposedValue ?? string.Empty;
    }

    private static string GenresToString(IEnumerable<string>? genres)
    {
        return genres is null ? string.Empty : string.Join(", ", genres);
    }

    private static List<string> ParseGenres(string value)
    {
        return value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
    }
}