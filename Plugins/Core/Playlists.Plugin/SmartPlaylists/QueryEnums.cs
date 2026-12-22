// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Playlists.Plugin.SmartPlaylists;

// The queryable properties of a track. Each maps to a column on the track-facet index (or a
// cross-cutting facet joined to it). Adding one is a localised change: a value here, a PropertyDescriptor
// in the catalog, and a column the suppliers populate.
internal enum TrackProperty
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
internal enum FilterOperator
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
internal enum LogicalOperator
{
    And,
    Or
}

// The unit of a relative-date value (e.g. "within last 30 Days").
internal enum DateUnit
{
    Days,
    Weeks,
    Months,
    Years
}

// The datatype family of a property, which determines its valid operators and value editor.
internal enum PropertyDataType
{
    String,
    Numeric,
    Date
}

// Tells the UI which value control to render for a property's value, so the user picks rather than types
// wherever possible.
internal enum ValueEditorKind
{
    Text,
    Genre,
    Rating,
    Duration,
    Number,
    RelativeDate
}