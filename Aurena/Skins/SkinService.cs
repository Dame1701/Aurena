// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Aurena.Core;
using Aurena.Core.Skins;
using Aurena.Themes;
using Aurena.UI.Editors;
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using Microsoft.Extensions.Logging;

namespace Aurena.Skins;

/// <summary>
///     Loads <c>.skin</c> files from <see cref="AurenaPaths.SkinsDirectory" /> and applies their
///     appearance live. Colours reuse <see cref="AccentColourService.SetBrush" /> (in-place brush
///     mutation) over the whole palette; fonts replace the App resource entry (a FontFamily can't be
///     mutated in place). Defaults are captured lazily the first time a key is overridden, so switching
///     to another skin (or back to "Default") restores anything the previous skin changed.
/// </summary>
internal sealed class SkinService : ISkinService
{
    private const string DefaultSkinName = "Default";

    // Each skin is a folder under SkinsDirectory holding this manifest plus its assets (fonts/, textures/).
    private const string ManifestFileName = "skin.json";

    // A colour override written as this literal (case-insensitive) resolves to the live accent colour.
    private const string AccentLabel = "accent";

    // Phase 1 is bundled-only: a skin may name one of the families the app ships. family → font source.
    private static readonly IReadOnlyDictionary<string, string> BundledFonts =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Inter"] = "Assets/Inter.ttf#Inter",
            ["IBM Plex Mono"] = "Assets/IBMPlexMono-Light.ttf#IBM Plex Mono Light"
        };

    private static readonly Uri AssemblyBaseUri = new("avares://Aurena/");

    private readonly ILogger<SkinService> _logger;

    // Pristine values captured the first time each key/font is overridden (before the skin touches it).
    private readonly Dictionary<(ThemeVariant Variant, string Key), Color> _brushDefaults = new();
    private readonly Dictionary<string, FontFamily> _fontDefaults = new(StringComparer.Ordinal);

    // What the currently-applied skin changed, so a switch restores anything the next skin leaves alone.
    private HashSet<(ThemeVariant Variant, string Key)> _activeBrushKeys = new();
    private HashSet<string> _activeFontKeys = new(StringComparer.Ordinal);

    // The active skin definition + the accent its "accent"-labelled colours currently resolve to, so a
    // later accent change can re-layer the colour overrides (ReapplyOverlay) without re-parsing the file.
    private SkinDefinition? _activeDefinition;
    private Color _currentAccent = AccentColourService.DefaultAccent;

    private List<string> _available = [DefaultSkinName];

    public SkinService(ILogger<SkinService> logger)
    {
        _logger = logger;
        RefreshAvailableSkins();
    }

    public IReadOnlyList<string> AvailableSkins => _available;

    public string? ActiveSkinName { get; private set; }

    public bool TransportAtTop { get; private set; }

    public Color? SkinAccent { get; private set; }

    public event EventHandler? SkinChanged;

    public void RefreshAvailableSkins()
    {
        var names = new List<string> { DefaultSkinName };
        try
        {
            if (Directory.Exists(AurenaPaths.SkinsDirectory))
            {
                foreach (var dir in Directory.EnumerateDirectories(AurenaPaths.SkinsDirectory))
                {
                    if (File.Exists(Path.Combine(dir, ManifestFileName)))
                    {
                        names.Add(Path.GetFileName(dir));
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to enumerate skins in {Directory}", AurenaPaths.SkinsDirectory);
        }

        _available = names;
    }

    public void Apply(string? skinName)
    {
        if (Application.Current is not { } app)
        {
            return;
        }

        if (string.IsNullOrEmpty(skinName) || string.Equals(skinName, DefaultSkinName, StringComparison.Ordinal))
        {
            ApplyDefinition(app, null, DefaultSkinName);
            return;
        }

        var path = Path.Combine(AurenaPaths.SkinsDirectory, skinName, ManifestFileName);
        SkinDefinition? definition = null;
        try
        {
            if (File.Exists(path))
            {
                definition = JsonSerializer.Deserialize(File.ReadAllText(path), SkinJsonContext.Default.SkinDefinition);
            }
            else
            {
                _logger.LogWarning("Skin '{Skin}' not found at {Path}; keeping defaults", skinName, path);
            }
        }
        catch (Exception ex)
        {
            // Parse failure applies nothing (no half-applied state); rich error reporting is a later phase.
            _logger.LogError(ex, "Failed to load skin '{Skin}'; keeping defaults", skinName);
            definition = null;
        }

        ApplyDefinition(app, definition, skinName);
    }

    /// <summary>
    ///     Re-applies the active skin's colour overrides on top of a freshly-set accent. "accent"-labelled
    ///     values resolve to <paramref name="accent" /> so they track the live accent without re-parsing.
    /// </summary>
    public void ReapplyOverlay(Color accent)
    {
        if (Application.Current is not { } app)
        {
            return;
        }

        _currentAccent = accent;
        ApplyColourLayer(app, _activeDefinition);
    }

    private void ApplyDefinition(Application app, SkinDefinition? definition, string skinName)
    {
        _activeDefinition = definition;
        _currentAccent = ReadLiveAccent(app);
        SkinAccent = ParseAccent(definition);

        ApplyColourLayer(app, definition);

        var newFontKeys = new HashSet<string>(StringComparer.Ordinal);
        if (definition?.Fonts is { } fonts)
        {
            ApplyFont(app, "AurenaDefaultFont", fonts.Default, newFontKeys);
            ApplyFont(app, "AurenaMonoFont", fonts.Mono, newFontKeys);
        }

        RestoreUntouched(_activeFontKeys, newFontKeys, key =>
        {
            if (_fontDefaults.TryGetValue(key, out var original))
            {
                app.Resources[key] = original;
            }
        });
        _activeFontKeys = newFontKeys;

        TransportAtTop = string.Equals(definition?.Layout?.TransportPosition, "top", StringComparison.OrdinalIgnoreCase);
        ActiveSkinName = definition is null ? null : skinName;
        SkinChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ApplyColourLayer(Application app, SkinDefinition? definition)
    {
        var newBrushKeys = new HashSet<(ThemeVariant Variant, string Key)>();
        if (definition?.Colours is { } colours)
        {
            ApplyVariantColours(app, ThemeVariant.Light, colours.Light, newBrushKeys);
            ApplyVariantColours(app, ThemeVariant.Dark, colours.Dark, newBrushKeys);
        }

        RestoreUntouched(_activeBrushKeys, newBrushKeys, key =>
        {
            if (_brushDefaults.TryGetValue(key, out var original))
            {
                AccentColourService.SetBrush(app, key.Variant, key.Key, original);
            }
        });
        _activeBrushKeys = newBrushKeys;
    }

    private void ApplyVariantColours(
        Application app,
        ThemeVariant variant,
        Dictionary<string, string>? overrides,
        HashSet<(ThemeVariant Variant, string Key)> tracked)
    {
        if (overrides is null)
        {
            return;
        }

        foreach (var (key, value) in overrides)
        {
            if (!TryResolveColour(value, _currentAccent, out var color))
            {
                _logger.LogWarning("Skin colour '{Key}' has an invalid value '{Value}'; skipped", key, value);
                continue;
            }

            var id = (variant, key);
            if (!_brushDefaults.ContainsKey(id)
                && app.TryGetResource(key, variant, out var existing)
                && existing is SolidColorBrush brush)
            {
                _brushDefaults[id] = brush.Color;
            }

            AccentColourService.SetBrush(app, variant, key, color);
            tracked.Add(id);
        }
    }

    /// <summary>
    ///     Resolves a skin colour value to a <see cref="Color" />: the literal "accent" (case-insensitive)
    ///     yields the live <paramref name="accent" />; anything else is parsed as a hex colour.
    /// </summary>
    internal static bool TryResolveColour(string? value, Color accent, out Color color)
    {
        if (string.Equals(value, AccentLabel, StringComparison.OrdinalIgnoreCase))
        {
            color = accent;
            return true;
        }

        return Color.TryParse(value, out color);
    }

    private Color? ParseAccent(SkinDefinition? definition)
    {
        if (string.IsNullOrWhiteSpace(definition?.Accent))
        {
            return null;
        }

        if (Color.TryParse(definition.Accent, out var accent))
        {
            return accent;
        }

        _logger.LogWarning("Skin accent '{Accent}' is not a valid colour; ignored", definition.Accent);
        return null;
    }

    // The live accent seeds "accent"-labelled overrides at apply time. Read back from Semi's primary brush
    // (what AccentColourService drives); a subsequent ReapplyOverlay corrects it to the exact accent colour.
    private static Color ReadLiveAccent(Application app) =>
        app.TryGetResource("SemiColorPrimary", ThemeVariant.Default, out var existing) && existing is SolidColorBrush brush
            ? brush.Color
            : AccentColourService.DefaultAccent;

    private void ApplyFont(Application app, string resourceKey, string? family, HashSet<string> tracked)
    {
        if (string.IsNullOrWhiteSpace(family))
        {
            return;
        }

        if (!BundledFonts.TryGetValue(family, out var source))
        {
            _logger.LogWarning("Skin font '{Family}' is not a bundled family; ignored", family);
            return;
        }

        if (!_fontDefaults.ContainsKey(resourceKey)
            && app.TryGetResource(resourceKey, null, out var existing)
            && existing is FontFamily original)
        {
            _fontDefaults[resourceKey] = original;
        }

        app.Resources[resourceKey] = new FontFamily(AssemblyBaseUri, source);
        tracked.Add(resourceKey);
    }

    private static void RestoreUntouched<T>(HashSet<T> previous, HashSet<T> current, Action<T> restore)
    {
        foreach (var key in previous)
        {
            if (!current.Contains(key))
            {
                restore(key);
            }
        }
    }
}
