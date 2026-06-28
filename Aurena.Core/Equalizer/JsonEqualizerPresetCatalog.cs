// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Core.Equalizer;

/// <summary>
///     Serves the EQ presets. The built-in defaults are an embedded JSON resource; at runtime they are
///     seeded once into a user-editable file in the data folder (so users can add presets or edit genre
///     aliases) and read back from there. A corrupt user file falls back to the built-in defaults.
/// </summary>
public sealed class JsonEqualizerPresetCatalog : IEqualizerPresetCatalog
{
    private const string ResourceName = "Aurena.Core.Equalizer.equalizer-presets.json";

    private readonly Dictionary<string, EqualizerPreset> _byName;
    private readonly ILogger _logger;

    // Designer/tests: the built-in defaults straight from the embedded resource, no disk involved.
    public JsonEqualizerPresetCatalog() : this(null)
    {
    }

    /// <param name="userFilePath">
    ///     Path to the user-editable catalog. When set, it is seeded from the built-in defaults if it is
    ///     missing, then loaded. <c>null</c> loads the built-in defaults only.
    /// </param>
    /// <param name="logger">Records a warning when a present user file can't be read (left null in tests).</param>
    public JsonEqualizerPresetCatalog(string? userFilePath, ILogger<JsonEqualizerPresetCatalog>? logger = null)
    {
        _logger = logger ?? NullLogger<JsonEqualizerPresetCatalog>.Instance;

        var defaults = ReadEmbeddedDefaults();
        var presets = userFilePath is null ? defaults : SeedAndLoad(userFilePath, defaults);

        Presets = presets;
        _byName = presets.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<EqualizerPreset> Presets { get; }

    public EqualizerPreset? Find(string? name)
        => name is not null && _byName.TryGetValue(name, out var preset) ? preset : null;

    // Write the built-in defaults out on first launch, then read the (possibly user-edited) file back.
    // Anything unreadable — file gone, or hand-edited into invalid JSON — degrades to the built-in
    // defaults rather than taking the whole app down over a cosmetic file; the user's own file is left
    // untouched so they can fix it, and we log a warning so the silent fallback is visible.
    private EqualizerPreset[] SeedAndLoad(string userFilePath, EqualizerPreset[] defaults)
    {
        try
        {
            if (!File.Exists(userFilePath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(userFilePath)!);
                using var source = OpenEmbeddedStream();
                using var destination = File.Create(userFilePath);
                source.CopyTo(destination);
            }

            using var stream = File.OpenRead(userFilePath);
            return Deserialize(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.LogWarning(ex,
                "Could not read the EQ preset catalog at '{PresetsPath}'; using the built-in defaults. "
                + "Fix or delete the file to restore your presets.", userFilePath);
            return defaults;
        }
    }

    private static EqualizerPreset[] ReadEmbeddedDefaults()
    {
        using var stream = OpenEmbeddedStream();
        return Deserialize(stream);
    }

    private static Stream OpenEmbeddedStream()
        => typeof(JsonEqualizerPresetCatalog).Assembly.GetManifestResourceStream(ResourceName)
           ?? throw new InvalidOperationException($"Embedded preset catalog '{ResourceName}' not found.");

    private static EqualizerPreset[] Deserialize(Stream stream)
        => JsonSerializer.Deserialize(stream, EqualizerPresetJsonContext.Default.EqualizerPresetArray)
           ?? throw new InvalidOperationException("Preset catalog deserialized to null.");
}
