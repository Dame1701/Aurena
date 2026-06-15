// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.SmartPlaylists;

// Describes one queryable property: its datatype, the operators that are valid for it, and which value
// editor the UI should show. This is the single extension seam — the UI and the validator both read
// the catalog rather than hard-coding property knowledge, so adding a property is one entry here.
public sealed record PropertyDescriptor(
    TrackProperty Property,
    string DisplayName,
    PropertyDataType DataType,
    IReadOnlyList<FilterOperator> ValidFilters,
    ValueEditorKind Editor);

public interface ITrackPropertyCatalog
{
    IReadOnlyList<PropertyDescriptor> Properties { get; }

    PropertyDescriptor Get(TrackProperty property);
}

// The canonical set of v1 properties. Valid operators are derived from the datatype so they stay
// consistent across every property of the same kind.
public sealed class TrackPropertyCatalog : ITrackPropertyCatalog
{
    private static readonly FilterOperator[] StringFilters =
    [
        FilterOperator.Contains, FilterOperator.DoesNotContain, FilterOperator.StartsWith,
        FilterOperator.EndsWith, FilterOperator.Equals, FilterOperator.NotEquals
    ];

    private static readonly FilterOperator[] NumericFilters =
    [
        FilterOperator.Equals, FilterOperator.NotEquals, FilterOperator.GreaterThan,
        FilterOperator.GreaterThanOrEqual, FilterOperator.LessThan, FilterOperator.LessThanOrEqual
    ];

    private static readonly FilterOperator[] DateFilters =
    [
        FilterOperator.Before, FilterOperator.After, FilterOperator.WithinLast, FilterOperator.NotWithinLast
    ];

    private readonly Dictionary<TrackProperty, PropertyDescriptor> _byProperty;

    public TrackPropertyCatalog()
    {
        Properties =
        [
            Text(TrackProperty.TrackName, "Track Name", ValueEditorKind.Text),
            Text(TrackProperty.AlbumName, "Album Name", ValueEditorKind.Text),
            Text(TrackProperty.ArtistName, "Artist", ValueEditorKind.Text),
            Text(TrackProperty.Genre, "Genre", ValueEditorKind.Genre),
            Numeric(TrackProperty.Duration, "Duration", ValueEditorKind.Duration),
            Numeric(TrackProperty.Rating, "Rating", ValueEditorKind.Rating),
            Numeric(TrackProperty.PlayCount, "Play Count", ValueEditorKind.Number),
            Date(TrackProperty.LastPlayed, "Last Played"),
            Date(TrackProperty.DateAdded, "Date Added")
        ];

        _byProperty = Properties.ToDictionary(p => p.Property);
    }

    public IReadOnlyList<PropertyDescriptor> Properties { get; }

    public PropertyDescriptor Get(TrackProperty property)
    {
        return _byProperty[property];
    }

    private static PropertyDescriptor Text(TrackProperty p, string name, ValueEditorKind editor)
    {
        return new PropertyDescriptor(p, name, PropertyDataType.String, StringFilters, editor);
    }

    private static PropertyDescriptor Numeric(TrackProperty p, string name, ValueEditorKind editor)
    {
        return new PropertyDescriptor(p, name, PropertyDataType.Numeric, NumericFilters, editor);
    }

    private static PropertyDescriptor Date(TrackProperty p, string name)
    {
        return new PropertyDescriptor(p, name, PropertyDataType.Date, DateFilters, ValueEditorKind.RelativeDate);
    }
}