// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.SmartPlaylists;

namespace Aurena.Playlists.SmartPlaylists;

// A filter operator paired with the human label shown in the dropdown.
internal sealed record FilterOption(FilterOperator Value, string Label);

// A track-limit choice. A null value means "no limit".
internal sealed record LimitOption(string Label, int? Value);

internal static class FilterOptionLabels
{
    public static string Describe(FilterOperator op)
    {
        return op switch
        {
            FilterOperator.Contains => "contains",
            FilterOperator.DoesNotContain => "does not contain",
            FilterOperator.StartsWith => "starts with",
            FilterOperator.EndsWith => "ends with",
            FilterOperator.Equals => "is",
            FilterOperator.NotEquals => "is not",
            FilterOperator.GreaterThan => "greater than",
            FilterOperator.GreaterThanOrEqual => "at least",
            FilterOperator.LessThan => "less than",
            FilterOperator.LessThanOrEqual => "at most",
            FilterOperator.Before => "before",
            FilterOperator.After => "after",
            FilterOperator.WithinLast => "in the last",
            FilterOperator.NotWithinLast => "not in the last",
            _ => op.ToString()
        };
    }
}