// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;

namespace Aurena.Core.Equalizer;

/// <summary>Serves the built-in presets read once from the JSON resource embedded in this assembly.</summary>
public sealed class JsonEqualizerPresetCatalog : IEqualizerPresetCatalog
{
    private const string ResourceName = "Aurena.Core.Equalizer.equalizer-presets.json";

    private readonly Dictionary<string, EqualizerPreset> _byName;

    public JsonEqualizerPresetCatalog()
    {
        var assembly = typeof(JsonEqualizerPresetCatalog).Assembly;
        using var stream = assembly.GetManifestResourceStream(ResourceName)
                           ?? throw new InvalidOperationException(
                               $"Embedded preset catalog '{ResourceName}' not found.");

        var presets = JsonSerializer.Deserialize(stream, EqualizerPresetJsonContext.Default.EqualizerPresetArray)
                      ?? throw new InvalidOperationException("Preset catalog deserialized to null.");

        Presets = presets;
        _byName = presets.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<EqualizerPreset> Presets { get; }

    public EqualizerPreset? Find(string? name)
    {
        return name is not null && _byName.TryGetValue(name, out var preset) ? preset : null;
    }
}