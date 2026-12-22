// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Playlists.Plugin.SmartPlaylists;

internal sealed record SmartPlaylistValidationResult(bool IsValid, IReadOnlyList<string> Errors)
{
    public static readonly SmartPlaylistValidationResult Valid = new(true, []);
}

// The authoritative gate on a definition: every rule's operator must be valid for its property's
// datatype, and its value's type must match that datatype. The UI prevents most invalid states by
// construction (it only offers valid operators and a type-matched value editor); this is the backstop
// on save and before the engine translates a definition.
internal sealed class SmartPlaylistValidator(ITrackPropertyCatalog catalog)
{
    public SmartPlaylistValidationResult Validate(SmartPlaylistDefinition definition)
    {
        var errors = new List<string>();

        if (definition.MaxTracks is <= 0)
        {
            errors.Add("Maximum tracks must be greater than zero, or unset for no limit.");
        }

        ValidateNode(definition.Root, errors);

        return errors.Count == 0
            ? SmartPlaylistValidationResult.Valid
            : new SmartPlaylistValidationResult(false, errors);
    }

    private void ValidateNode(QueryNode node, List<string> errors)
    {
        switch (node)
        {
            case RuleGroup group:
                foreach (var child in group.Children)
                {
                    ValidateNode(child, errors);
                }

                break;
            case Rule rule:
                ValidateRule(rule, errors);
                break;
        }
    }

    private void ValidateRule(Rule rule, List<string> errors)
    {
        var descriptor = catalog.Get(rule.Property);

        if (!descriptor.ValidFilters.Contains(rule.Operator))
        {
            errors.Add($"'{rule.Operator}' is not a valid filter for {descriptor.DisplayName}.");
        }

        if (!ValueMatchesType(rule.Value, descriptor.DataType))
        {
            errors.Add($"The value for {descriptor.DisplayName} does not match its {descriptor.DataType} type.");
        }
    }

    private static bool ValueMatchesType(QueryValue value, PropertyDataType type)
    {
        return type switch
        {
            PropertyDataType.String => value is TextValue,
            PropertyDataType.Numeric => value is NumberValue,
            PropertyDataType.Date => value is AbsoluteDateValue or RelativeDateValue,
            _ => false
        };
    }
}