// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Equalizer;

/// <summary>
///     The set of EQ presets available to the app. v1 serves the bundled built-ins; a later
///     iteration layers user-defined presets from the database on top behind this same interface.
/// </summary>
public interface IEqualizerPresetCatalog
{
    IReadOnlyList<EqualizerPreset> Presets { get; }

    /// <summary>The preset with this exact name, or null. Used by the dropdown and genre bindings.</summary>
    EqualizerPreset? Find(string? name);
}
