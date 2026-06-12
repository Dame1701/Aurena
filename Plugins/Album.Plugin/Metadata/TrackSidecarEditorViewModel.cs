// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Linq;
using System.Windows.Input;
using Album.Plugin.Data.Models;
using Album.Plugin.Tracks;
using ReactiveUI;

namespace Album.Plugin.Metadata;

internal class TrackSidecarEditorViewModel : ReactiveObject
{
    private const string TitleField = "Title";
    private const string TrackNumberField = "TrackNumber";
    private const string DiscNumberField = "DiscNumber";
    private const string MbRecordingIdField = "MbRecordingId";
    private const string GenresField = "Genres";
    private const string ConfidenceField = "Confidence";
    private const string FingerprintedAtField = "FingerprintedAt";
    private readonly Action _navigateBack;
    private readonly TrackViewModel _track;

    public TrackSidecarEditorViewModel(TrackViewModel track, Action navigateBack)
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
            new SidecarFieldRowViewModel(TitleField, "Title", orig?.Title, prop?.Title),
            new SidecarFieldRowViewModel(TrackNumberField, "Track Number", orig?.TrackNumber.ToString(),
                prop?.TrackNumber.ToString()),
            new SidecarFieldRowViewModel(DiscNumberField, "Disc Number", orig?.DiscNumber.ToString(),
                prop?.DiscNumber.ToString()),
            new SidecarFieldRowViewModel(MbRecordingIdField, "MusicBrainz Recording ID", orig?.MbRecordingId,
                prop?.MbRecordingId),
            new SidecarFieldRowViewModel(GenresField, "Genres",
                GenresToString(orig?.Genres),
                GenresToString(prop?.Genres)),
            new SidecarFieldRowViewModel(ConfidenceField, "Confidence",
                FormatConfidence(orig?.Confidence),
                FormatConfidence(prop?.Confidence),
                true),
            new SidecarFieldRowViewModel(FingerprintedAtField, "Fingerprinted At",
                FormatTimestamp(orig?.FingerprintedAt),
                FormatTimestamp(prop?.FingerprintedAt),
                true)
        ];

        Fields.Select(f => f.WhenAnyValue(x => x.ProposedValue))
            .Merge()
            .Subscribe(_ => this.RaisePropertyChanged(nameof(HasChanges)));

        SaveCommand = ReactiveCommand.CreateFromTask(SaveAsync);
        BackCommand = ReactiveCommand.CreateFromTask(GoBackAsync);
    }

    public string TrackDisplayIndex { get; }
    public string TrackDisplayName { get; }
    public string TrackDisplayDuration { get; }

    public IReadOnlyList<SidecarFieldRowViewModel> Fields { get; }

    public ICommand SaveCommand { get; }
    public ICommand BackCommand { get; }

    public bool HasChanges => Fields.Any(f => f.ProposedValue != f.CurrentValue);

    private bool HasEdits => Fields.Any(f => f.IsDirty);

    private Task SaveAsync()
    {
        var source = _track.ProposedSidecar ?? _track.OriginalSidecar ?? new TrackSidecar();

        var saved = new TrackSidecar
        {
            Title = GetField(TitleField) is { Length: > 0 } t ? t : source.Title,
            MbRecordingId = GetField(MbRecordingIdField),
            TrackNumber = uint.TryParse(GetField(TrackNumberField), out var tn) ? tn : source.TrackNumber,
            DiscNumber = uint.TryParse(GetField(DiscNumberField), out var dn) ? dn : source.DiscNumber,
            Confidence = source.Confidence,
            FingerprintedAt = source.FingerprintedAt,
            Genres = ParseGenres(GetField(GenresField))
        };

        _track.ProposedSidecar = saved;
        _track.OriginalSidecar = saved.Clone();

        if (!string.IsNullOrEmpty(saved.Title))
        {
            _track.EditName = saved.Title;
        }

        if (saved.TrackNumber > 0)
        {
            _track.EditIndex = saved.TrackNumber.ToString();
        }

        _navigateBack();
        return Task.CompletedTask;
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

    private static string FormatDuration(TimeSpan duration)
    {
        return duration.TotalHours >= 1
            ? duration.ToString(@"h\:mm\:ss")
            : duration.ToString(@"m\:ss");
    }

    private static string FormatConfidence(double? confidence)
    {
        return confidence is null ? string.Empty : confidence.Value.ToString("P0");
    }

    private static string FormatTimestamp(DateTimeOffset? ts)
    {
        return ts is null or { Ticks: 0 } ? string.Empty : ts.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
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