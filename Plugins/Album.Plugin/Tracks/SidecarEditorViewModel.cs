// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Album.Plugin.Data.Models;
using ReactiveUI;

namespace Album.Plugin.Tracks;

public class SidecarEditorViewModel : ReactiveObject
{
    private readonly Action _navigateBack;
    private readonly TrackViewModel _track;

    public SidecarEditorViewModel(TrackViewModel track, Action navigateBack)
    {
        _track = track;
        _navigateBack = navigateBack;

        TrackDisplayIndex = track.EditIndex;
        TrackDisplayName = track.EditName;
        TrackDisplayDuration = FormatDuration(track.Track.Duration);

        var orig = track.OriginalSidecar;
        var prop = track.ProposedSidecar ?? track.OriginalSidecar;

        Fields =
        [
            new SidecarFieldRowViewModel("Disc Number", orig?.DiscNumber.ToString(), prop?.DiscNumber.ToString()),
            new SidecarFieldRowViewModel("MusicBrainz Recording ID", orig?.MbRecordingId, prop?.MbRecordingId),
            new SidecarFieldRowViewModel("Genres",
                GenresToString(orig?.Genres),
                GenresToString(prop?.Genres))
        ];

        SaveCommand = ReactiveCommand.CreateFromTask(SaveAsync);
        BackCommand = ReactiveCommand.CreateFromTask(GoBackAsync);
    }

    public string TrackDisplayIndex { get; }
    public string TrackDisplayName { get; }
    public string TrackDisplayDuration { get; }

    public IReadOnlyList<SidecarFieldRowViewModel> Fields { get; }

    public ICommand SaveCommand { get; }
    public ICommand BackCommand { get; }

    private bool HasChanges => Fields.Any(f => f.IsDirty);

    private Task SaveAsync()
    {
        var source = _track.ProposedSidecar ?? _track.OriginalSidecar ?? new TrackSidecar();

        var saved = new TrackSidecar
        {
            MbRecordingId = GetField("MusicBrainz Recording ID"),
            Title = source.Title,
            Artist = source.Artist,
            Album = source.Album,
            Year = source.Year,
            TrackNumber = source.TrackNumber,
            DiscNumber = uint.TryParse(GetField("Disc Number"), out var dn) ? dn : source.DiscNumber,
            Confidence = source.Confidence,
            FingerprintedAt = source.FingerprintedAt,
            ReleaseCandidates = source.ReleaseCandidates,
            Genres = ParseGenres(GetField("Genres"))
        };

        _track.ProposedSidecar = saved;
        _track.OriginalSidecar = saved.Clone();

        _navigateBack();
        return Task.CompletedTask;
    }

    private async Task GoBackAsync()
    {
        if (HasChanges)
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

    private static string FormatDuration(TimeSpan duration)
    {
        return duration.TotalHours >= 1
            ? duration.ToString(@"h\:mm\:ss")
            : duration.ToString(@"m\:ss");
    }

    private static string GenresToString(IEnumerable<string>? genres) =>
        genres is null ? string.Empty : string.Join(", ", genres);

    private static List<string> ParseGenres(string value) =>
        value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
}