// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Equaliser;

/// <summary>
///     The set of EQ presets available to the app. v1 serves the bundled built-ins; a later
///     iteration layers user-defined presets from the database on top behind this same interface.
/// </summary>
public interface IEqualiserPresetCatalog
{
    IReadOnlyList<EqualiserPreset> Presets { get; }

    /// <summary>The preset with this exact name, or null. Used by the dropdown and genre bindings.</summary>
    EqualiserPreset? Find(string? name);
}