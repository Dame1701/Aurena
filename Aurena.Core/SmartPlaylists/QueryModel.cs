// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json.Serialization;

namespace Aurena.Core.SmartPlaylists;

// The query a smart playlist is defined by. A node is either a leaf Rule or a RuleGroup that combines
// children with AND/OR. Groups can nest arbitrarily; the v1 UI only builds a single flat group, but the
// model supports nested grouping so a grouped UI can come later with no model change.
// Polymorphic so the definition round-trips through System.Text.Json (it is persisted as JSON on the
// smart playlist and travels over the remote API).
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(RuleGroup), "group")]
[JsonDerivedType(typeof(Rule), "rule")]
public abstract record QueryNode;

public sealed record RuleGroup(LogicalOperator Operator, IReadOnlyList<QueryNode> Children) : QueryNode
{
    public static RuleGroup Empty(LogicalOperator op = LogicalOperator.And)
    {
        return new RuleGroup(op, []);
    }
}

public sealed record Rule(TrackProperty Property, FilterOperator Operator, QueryValue Value) : QueryNode;

// A typed value carried by a rule. The concrete type must match the property's PropertyDataType
// (validated before execution): text for String, number for Numeric, an absolute or relative date for
// Date.
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(TextValue), "text")]
[JsonDerivedType(typeof(NumberValue), "number")]
[JsonDerivedType(typeof(AbsoluteDateValue), "date")]
[JsonDerivedType(typeof(RelativeDateValue), "relative")]
public abstract record QueryValue;

public sealed record TextValue(string Text) : QueryValue;

public sealed record NumberValue(double Number) : QueryValue;

public sealed record AbsoluteDateValue(DateTime DateUtc) : QueryValue;

// A date expressed relative to "now", resolved at execution time (e.g. Within last 30 Days).
public sealed record RelativeDateValue(int Amount, DateUnit Unit) : QueryValue;

// One level of ordering applied to the result.
public sealed record SortDefinition(TrackProperty Property, bool Descending);

// The complete, serialisable definition stored on a smart playlist and handed to the engine.
public sealed record SmartPlaylistDefinition(
    RuleGroup Root,
    IReadOnlyList<SortDefinition> Sorts,
    int? MaxTracks);