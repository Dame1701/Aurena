// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -

namespace Albums.Plugin.Metadata;

internal sealed class TrackSidecarEditorViewModel : SidecarEditorViewModelBase
{
    private const string TitleField = "Title";
    private const string TrackNumberField = "TrackNumber";
    private const string DiscNumberField = "DiscNumber";
    private const string MbRecordingIdField = "MbRecordingId";
    private const string GenresField = "Genres";
    private const string ConfidenceField = "Confidence";
    private const string FingerprintedAtField = "FingerprintedAt";
    private readonly Action<TrackSidecar> _onSave;
    private readonly TrackSidecar _source;

    // The track is described by what the editor shows (its index, name and length) and the sidecars it
    // compares; a saved sidecar goes back through onSave, so the editor never touches the track's own model.
    public TrackSidecarEditorViewModel(
        TrackSidecar? original,
        TrackSidecar? proposed,
        string trackDisplayIndex,
        string trackDisplayName,
        TimeSpan trackDuration,
        Action<TrackSidecar> onSave,
        Action navigateBack,
        IEditorDialogs dialogs)
        : base(Rows(original, proposed ?? original), navigateBack, dialogs)
    {
        _onSave = onSave;
        _source = proposed ?? original ?? new TrackSidecar();

        TrackDisplayIndex = trackDisplayIndex;
        TrackDisplayName = trackDisplayName;
        TrackDisplayDuration = FormatDuration(trackDuration);
    }

    public string TrackDisplayIndex { get; }
    public string TrackDisplayName { get; }
    public string TrackDisplayDuration { get; }

    private static SidecarFieldRowViewModel[] Rows(TrackSidecar? orig, TrackSidecar? prop)
        =>
        [
            new(TitleField, "Title", orig?.Title, prop?.Title),
            new(TrackNumberField, "Track Number", orig?.TrackNumber.ToString(), prop?.TrackNumber.ToString()),
            new(DiscNumberField, "Disc Number", orig?.DiscNumber.ToString(), prop?.DiscNumber.ToString()),
            new(MbRecordingIdField, "MusicBrainz Recording ID", orig?.MbRecordingId, prop?.MbRecordingId),
            new(GenresField, "Genres", GenresToString(orig?.Genres), GenresToString(prop?.Genres)),
            new(ConfidenceField, "Confidence",
                FormatConfidence(orig?.Confidence), FormatConfidence(prop?.Confidence), true),
            new(FingerprintedAtField, "Fingerprinted At",
                FormatTimestamp(orig?.FingerprintedAt), FormatTimestamp(prop?.FingerprintedAt), true)
        ];

    protected override void Save()
    {
        // A title or number the user cleared or garbled keeps the sidecar's own value rather than blanking the track.
        _onSave(new TrackSidecar
        {
            Title = GetField(TitleField) is { Length: > 0 } t ? t : _source.Title,
            MbRecordingId = GetField(MbRecordingIdField),
            TrackNumber = uint.TryParse(GetField(TrackNumberField), out var tn) ? tn : _source.TrackNumber,
            DiscNumber = uint.TryParse(GetField(DiscNumberField), out var dn) ? dn : _source.DiscNumber,
            Confidence = _source.Confidence,
            FingerprintedAt = _source.FingerprintedAt,
            Genres = ParseGenres(GetField(GenresField))
        });
    }

    private static string FormatDuration(TimeSpan duration)
        => duration.TotalHours >= 1
            ? duration.ToString(@"h\:mm\:ss")
            : duration.ToString(@"m\:ss");

    private static string FormatConfidence(double? confidence)
        => confidence is null ? string.Empty : confidence.Value.ToString("P0");

    private static string FormatTimestamp(DateTimeOffset? ts)
        => ts is null or { Ticks: 0 } ? string.Empty : ts.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
}
