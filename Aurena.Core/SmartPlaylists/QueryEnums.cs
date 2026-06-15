// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.SmartPlaylists;

// The queryable properties of a track. Each maps to a column on the track-facet index (or a
// cross-cutting facet joined to it). Adding one is a localised change: a value here, a PropertyDescriptor
// in the catalog, and a column the suppliers populate.
public enum TrackProperty
{
    TrackName,
    AlbumName,
    ArtistName,
    Genre,
    Duration,
    Rating,
    PlayCount,
    LastPlayed,
    DateAdded
}

// The comparison a rule applies. Which operators are valid for a property is decided by its
// PropertyDataType, surfaced through the catalog so the UI only ever offers valid choices.
public enum FilterOperator
{
    // String
    Contains,
    DoesNotContain,
    StartsWith,
    EndsWith,
    Equals,
    NotEquals,

    // Numeric
    GreaterThan,
    GreaterThanOrEqual,
    LessThan,
    LessThanOrEqual,

    // Date
    Before,
    After,
    WithinLast,
    NotWithinLast
}

// How sibling rules in a group combine.
public enum LogicalOperator
{
    And,
    Or
}

// The unit of a relative-date value (e.g. "within last 30 Days").
public enum DateUnit
{
    Days,
    Weeks,
    Months,
    Years
}

// The datatype family of a property, which determines its valid operators and value editor.
public enum PropertyDataType
{
    String,
    Numeric,
    Date
}

// Tells the UI which value control to render for a property's value, so the user picks rather than types
// wherever possible.
public enum ValueEditorKind
{
    Text,
    Genre,
    Rating,
    Duration,
    Number,
    RelativeDate
}
