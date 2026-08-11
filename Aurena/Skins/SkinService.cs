// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core;
using Aurena.Core.Skins;
using Aurena.Themes;
using Aurena.UI.Editors;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.Logging;
using Timer = System.Threading.Timer;

namespace Aurena.Skins;

/// <summary>
///     Loads a skin folder's <c>skin.json</c> from <see cref="AurenaPaths.SkinsDirectory" /> and applies its
///     appearance live. Colours reuse <see cref="AccentColourService.SetBrush" /> (in-place brush mutation)
///     over the whole palette; fonts and image backgrounds replace the App resource entry (a FontFamily /
///     ImageBrush can't be mutated in place). Fonts resolve from the skin's own <c>fonts/</c> folder (or a
///     shipped family); surface backgrounds tile an image from <c>textures/</c> and can drop panel opacity so
///     a backdrop shows through. Defaults are captured lazily the first time a key is touched, so switching
///     skin (or back to "Default") restores anything the previous skin changed.
/// </summary>
internal sealed class SkinService : ISkinService, IDisposable
{
    private const string DefaultSkinName = "Default";

    // Each skin is a folder under SkinsDirectory holding this manifest plus its assets (fonts/, textures/).
    private const string ManifestFileName = "skin.json";

    // A colour override written as this literal (case-insensitive) resolves to the live accent colour.
    private const string AccentLabel = "accent";

    // The manifest format this service understands; a skin declaring a higher version is applied best-effort
    // (unknown fields are ignored) with a warning, rather than rejected.
    private const int SupportedSchemaVersion = 1;

    private const string GridArtworkOpacityKey = "AurenaGridArtworkOpacity";

    // Editors write a manifest in several bursts; coalesce a run of file events into a single reload.
    private static readonly TimeSpan ReloadDebounce = TimeSpan.FromMilliseconds(250);

    // Phase 1 is bundled-only: a skin may name one of the families the app ships. family → font source.
    private static readonly IReadOnlyDictionary<string, string> BundledFonts =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Inter"] = "Assets/Inter.ttf#Inter",
            ["IBM Plex Mono"] = "Assets/IBMPlexMono-Light.ttf#IBM Plex Mono Light"
        };

    private static readonly Uri AssemblyBaseUri = new("avares://Aurena/");

    // The active skin's fonts/ folder is registered under this collection key; a skin font family is then
    // referenced as "fonts:AurenaSkinFonts#Family". Re-registered per apply (one skin active at a time).
    private static readonly Uri SkinFontCollectionKey = new("fonts:AurenaSkinFonts");

    // Surface opacity is variant-independent, but each variant owns its own brush instance, so both are set.
    private static readonly ThemeVariant[] SkinVariants = [ThemeVariant.Light, ThemeVariant.Dark];

    // Pristine values captured the first time each key/font is overridden (before the skin touches it).
    private readonly Dictionary<(ThemeVariant Variant, string Key), Color> _brushDefaults = new();

    // Live-reload plumbing: the watcher fires on a threadpool thread, so a debounced reload is marshalled
    // onto the UI thread (Apply mutates Application resources / the FontManager) via the injected dispatcher.
    private readonly IDispatcher _dispatcher;
    private readonly Dictionary<string, FontFamily> _fontDefaults = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _fontSizeDefaults = new(StringComparer.Ordinal);

    private readonly ILogger<SkinService> _logger;
    private HashSet<string> _activeBorderKeys = new(StringComparer.Ordinal);

    // What the currently-applied skin changed, so a switch restores anything the next skin leaves alone.
    private HashSet<(ThemeVariant Variant, string Key)> _activeBrushKeys = new();

    // The active skin definition + the accent its "accent"-labelled colours currently resolve to, so a
    // later accent change can re-layer the colour overrides (ReapplyOverlay) without re-parsing the file.
    private SkinDefinition? _activeDefinition;
    private HashSet<string> _activeFontKeys = new(StringComparer.Ordinal);
    private HashSet<string> _activeFontSizeKeys = new(StringComparer.Ordinal);
    private HashSet<string> _activeImageKeys = new(StringComparer.Ordinal);
    private string? _activeSkinFolder;

    private List<string> _available = [DefaultSkinName];
    private Color _currentAccent = AccentColourService.DefaultAccent;
    private Timer? _reloadDebounce;

    // Family names loaded from the active skin's fonts/ folder, so ApplyFont knows to reference the skin
    // collection rather than a shipped family.
    private HashSet<string> _skinFontFamilies = new(StringComparer.OrdinalIgnoreCase);
    private FileSystemWatcher? _watcher;

    // Surface images live at app-root (one entry per brush key, variant-independent), so a light/dark toggle
    // needs the variant-appropriate image re-applied by hand — we watch the app's actual variant to do so.
    private bool _watchingVariant;

    public SkinService(ILogger<SkinService> logger, IDispatcher dispatcher)
    {
        _logger = logger;
        _dispatcher = dispatcher;
        RefreshAvailableSkins();
    }

    public void Dispose()
    {
        StopWatching();
        if (_watchingVariant && Application.Current is { } app)
        {
            app.ActualThemeVariantChanged -= OnActualThemeVariantChanged;
            _watchingVariant = false;
        }
    }

    public IReadOnlyList<string> AvailableSkins => _available;

    public string? ActiveSkinName { get; private set; }

    public bool TransportAtTop { get; private set; }

    public bool EditorOnRight { get; private set; }

    public double? CollapsedEditorWidth { get; private set; }

    public double SkinUiScale { get; private set; } = 1.0;

    public Color? SkinAccent { get; private set; }

    public bool SkinSupportsLight { get; private set; } = true;

    public bool SkinSupportsDark { get; private set; } = true;

    public SkinLoadError? LastError { get; private set; }

    public event EventHandler? SkinChanged;

    public event EventHandler? AvailableSkinsChanged;

    public void RefreshAvailableSkins()
    {
        var names = new List<string>
        {
            DefaultSkinName
        };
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

    public int ResetBundledSkins()
    {
        var restored = StartupBootstrap.ResetBundledSkins();
        RefreshAvailableSkins();

        // If the active skin is one of the restored built-ins, its files just reverted on disk, so reload it to
        // drop any live edits. A Default or user-authored skin is untouched, so leave it applied as-is.
        if (ActiveSkinName is { } active && restored.Contains(active))
        {
            Apply(active);
        }

        return restored.Count;
    }

    public void Apply(string? skinName)
    {
        if (Application.Current is not { } app)
        {
            return;
        }

        if (string.IsNullOrEmpty(skinName) || string.Equals(skinName, DefaultSkinName, StringComparison.Ordinal))
        {
            LastError = null;
            ApplyDefinition(app, null, DefaultSkinName, null);
            return;
        }

        var (outcome, definition, error) = ResolveSkin(AurenaPaths.SkinsDirectory, skinName);
        switch (outcome)
        {
            case SkinLoadOutcome.Missing:
                // The skin's folder/manifest is gone (e.g. an imported skin the user deleted on disk). There is
                // nothing to apply and nothing the user did wrong, so fall back to the built-in Default
                // appearance rather than stranding them on a broken skin with a manifest error.
                _logger.LogInformation("Skin '{Skin}' is no longer present; falling back to Default", skinName);
                LastError = null;
                ApplyDefinition(app, null, DefaultSkinName, null);
                return;

            case SkinLoadOutcome.Malformed:
                // A malformed manifest applies nothing (no half-applied state); the located error lets the
                // Appearance editor point the author at the exact line/column/path.
                _logger.LogError("Failed to load skin '{Skin}'; keeping defaults: {Error}", skinName, error!.Message);
                LastError = error;
                ApplyDefinition(app, null, skinName, null);
                return;

            default:
                LastError = null;
                WarnOnUnsupportedSchema(skinName, definition);
                ApplyDefinition(app, definition, skinName,
                    definition is null ? null : Path.Combine(AurenaPaths.SkinsDirectory, skinName));
                return;
        }
    }

    // Reads a skin's manifest from its folder and classifies the result: Loaded with the parsed definition,
    // Missing when the folder/manifest is absent (the skin was removed on disk — the caller falls back to
    // Default), or Malformed with a located error when the JSON is invalid. Pure file/JSON work, so it is unit
    // tested directly against a temp skins folder.
    internal static (SkinLoadOutcome Outcome, SkinDefinition? Definition, SkinLoadError? Error) ResolveSkin(
        string skinsDirectory, string skinName)
    {
        var path = Path.Combine(skinsDirectory, skinName, ManifestFileName);
        if (!File.Exists(path))
        {
            return (SkinLoadOutcome.Missing, null, null);
        }

        try
        {
            var definition = JsonSerializer.Deserialize(File.ReadAllText(path), SkinJsonContext.Default.SkinDefinition);
            return (SkinLoadOutcome.Loaded, definition, null);
        }
        catch (JsonException ex)
        {
            return (SkinLoadOutcome.Malformed, null,
                new SkinLoadError(skinName, ex.Message, ex.LineNumber, ex.BytePositionInLine, ex.Path, DateTimeOffset.Now));
        }
        catch (Exception ex)
        {
            return (SkinLoadOutcome.Malformed, null,
                new SkinLoadError(skinName, ex.Message, null, null, null, DateTimeOffset.Now));
        }
    }

    // Live reload is an authoring aid, off by default and never persisted — a toggle in the Appearance editor
    // turns it on for the session. Only while on do we hold an inotify watch on the skins folder.
    public void SetLiveReloadEnabled(bool enabled)
    {
        if (enabled)
        {
            StartWatching();
        }
        else
        {
            StopWatching();
        }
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

    private void WarnOnUnsupportedSchema(string skinName, SkinDefinition? definition)
    {
        if (definition is { SchemaVersion: > SupportedSchemaVersion })
        {
            _logger.LogWarning(
                "Skin '{Skin}' declares schemaVersion {Version}, newer than supported {Supported}; unknown fields are ignored",
                skinName, definition.SchemaVersion, SupportedSchemaVersion);
        }
    }

    // Watches the skins folder so an author editing a manifest (or dropping in a new skin folder) sees the
    // change live. Every reload is debounced and re-dispatched onto the UI thread by OnSkinsFolderChanged.
    private void StartWatching()
    {
        if (_watcher is not null)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(AurenaPaths.SkinsDirectory);
            _reloadDebounce = new Timer(_ => _dispatcher.Post(ReloadFromDisk), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _watcher = new FileSystemWatcher(AurenaPaths.SkinsDirectory)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.DirectoryName
            };
            _watcher.Changed += OnSkinsFolderChanged;
            _watcher.Created += OnSkinsFolderChanged;
            _watcher.Deleted += OnSkinsFolderChanged;
            _watcher.Renamed += OnSkinsFolderChanged;
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to watch skins folder {Directory} for live reload", AurenaPaths.SkinsDirectory);
        }
    }

    private void StopWatching()
    {
        _watcher?.Dispose();
        _watcher = null;
        _reloadDebounce?.Dispose();
        _reloadDebounce = null;
    }

    private void OnSkinsFolderChanged(object sender, FileSystemEventArgs e) =>
        _reloadDebounce?.Change(ReloadDebounce, Timeout.InfiniteTimeSpan);

    // Runs on the UI thread (posted by the debounce timer): refresh the picker, then re-apply the active skin
    // so an in-place edit repaints. Idempotent — re-applying identical values is a no-op mutation.
    private void ReloadFromDisk()
    {
        RefreshAvailableSkins();
        AvailableSkinsChanged?.Invoke(this, EventArgs.Empty);
        if (ActiveSkinName is { } name)
        {
            Apply(name);
        }

        ForceFullRelayout();
    }

    // A DynamicResource font-size edit re-measures each TextBlock, but the virtualized media grids
    // (ItemsRepeater + UniformGridLayout) keep their realized items' cached slot size until re-realized, so a
    // grown caption clips until you switch tabs. Live reload is an authoring aid, so after an edit just force a
    // full measure/arrange pass over every open window and let the edit reflow immediately. Heavy, but it only
    // runs while live reload is on.
    private static void ForceFullRelayout()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return;
        }

        foreach (var window in desktop.Windows)
        {
            foreach (var layoutable in window.GetVisualDescendants().OfType<Layoutable>())
            {
                layoutable.InvalidateMeasure();
                layoutable.InvalidateArrange();
            }
        }
    }

    private void ApplyDefinition(Application app, SkinDefinition? definition, string skinName, string? skinFolder)
    {
        _activeDefinition = definition;
        _activeSkinFolder = skinFolder;
        _currentAccent = ReadLiveAccent(app);
        SkinAccent = ParseAccent(definition);
        (SkinSupportsLight, SkinSupportsDark) = ResolveSupportedModes(definition);
        EnsureVariantWatch(app);

        ApplyColourLayer(app, definition);

        RegisterSkinFonts(skinFolder);
        var newFontKeys = new HashSet<string>(StringComparer.Ordinal);
        if (definition?.Fonts is { } fonts)
        {
            // AurenaDefaultFont/AurenaMonoFont are our own keys; DefaultFontFamily/CodeFontFamily are the
            // ones Semi's control templates actually bind, so overriding those is what reskins the bulk of
            // the UI text (our TopLevel inheritance alone is shadowed by Semi's per-control font binding).
            ApplyFont(app, "AurenaDefaultFont", fonts.Default?.Face, newFontKeys);
            ApplyFont(app, "DefaultFontFamily", fonts.Default?.Face, newFontKeys);
            ApplyFont(app, "AurenaMonoFont", fonts.Mono?.Face, newFontKeys);
            ApplyFont(app, "CodeFontFamily", fonts.Mono?.Face, newFontKeys);
        }

        RestoreUntouched(_activeFontKeys, newFontKeys, key =>
        {
            if (_fontDefaults.TryGetValue(key, out var original))
            {
                app.Resources[key] = original;
            }
        });
        _activeFontKeys = newFontKeys;

        ApplySurfaceImages(app, definition, skinFolder);
        ApplyBorder(app, definition);
        ApplyGridArtwork(app, definition);
        ApplyFontSizes(app, definition);

        TransportAtTop = string.Equals(definition?.Layout?.TransportPosition, "top", StringComparison.OrdinalIgnoreCase);
        EditorOnRight = string.Equals(definition?.Layout?.EditorSide, "right", StringComparison.OrdinalIgnoreCase);
        CollapsedEditorWidth = definition?.Layout?.CollapsedEditorWidth;
        SkinUiScale = definition?.Fonts?.UiScale ?? 1.0;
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

        ApplySurfaceColours(app, definition, newBrushKeys);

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

            if (!app.TryGetResource(key, variant, out var existing) || existing is not SolidColorBrush brush)
            {
                _logger.LogWarning("Skin colour key '{Key}' is not a known palette brush; skipped", key);
                continue;
            }

            var id = (variant, key);
            if (!_brushDefaults.ContainsKey(id))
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

    // The variants a skin targets are inferred from which per-variant colours it defines — in the colours
    // section or a surface fill. Naming only "dark" (in either) is dark-only, only "light" is light-only, both
    // is both. A skin that names neither (e.g. a texture-, image- or font-only skin) constrains nothing, so
    // both modes stay available.
    private static (bool Light, bool Dark) ResolveSupportedModes(SkinDefinition? definition)
    {
        var light = definition?.Colours?.Light is not null;
        var dark = definition?.Colours?.Dark is not null;

        if (definition?.Surfaces is { } surfaces)
        {
            foreach (var (surface, _) in EnumerateSurfaces(surfaces))
            {
                light |= surface.Colour?.Light is not null;
                dark |= surface.Colour?.Dark is not null;
            }
        }

        return light || dark ? (light, dark) : (true, true);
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

        if (ResolveFontFamily(family) is not { } fontFamily)
        {
            _logger.LogWarning("Skin font '{Family}' is neither in the skin's fonts folder nor a shipped family; ignored", family);
            return;
        }

        if (!_fontDefaults.ContainsKey(resourceKey)
            && app.TryGetResource(resourceKey, null, out var existing)
            && existing is FontFamily original)
        {
            _fontDefaults[resourceKey] = original;
        }

        app.Resources[resourceKey] = fontFamily;
        tracked.Add(resourceKey);
    }

    // A skin may name a family it ships in its own fonts/ folder (preferred) or one the app bundles. A
    // variable font's glyph typeface can register under its default-instance name (e.g. "Space Grotesk
    // Light") rather than the typographic family ("Space Grotesk"), so fall back to a prefix match and
    // reference the actual loaded name.
    private FontFamily? ResolveFontFamily(string family)
    {
        var match = _skinFontFamilies.FirstOrDefault(f => string.Equals(f, family, StringComparison.OrdinalIgnoreCase))
                    ?? _skinFontFamilies.FirstOrDefault(f => f.StartsWith(family, StringComparison.OrdinalIgnoreCase));

        if (match is not null)
        {
            return new FontFamily($"{SkinFontCollectionKey.OriginalString}#{match}");
        }

        return BundledFonts.TryGetValue(family, out var source)
            ? new FontFamily(AssemblyBaseUri, source)
            : null;
    }

    // Registers the active skin's fonts/ folder as a font collection (or clears it for Default / a skin with
    // no fonts), so ResolveFontFamily can hand out "fonts:AurenaSkinFonts#Family" references.
    private void RegisterSkinFonts(string? skinFolder)
    {
        _skinFontFamilies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        FontManager.Current.RemoveFontCollection(SkinFontCollectionKey);

        if (skinFolder is null)
        {
            return;
        }

        var fontsDir = Path.Combine(skinFolder, "fonts");
        if (!Directory.Exists(fontsDir))
        {
            return;
        }

        try
        {
            var collection = new EmbeddedFontCollection(SkinFontCollectionKey, DirectoryFileUri(fontsDir));
            FontManager.Current.AddFontCollection(collection);
            foreach (var loaded in collection)
            {
                _skinFontFamilies.Add(loaded.Name);
            }

            if (_skinFontFamilies.Count == 0)
            {
                _logger.LogWarning("Skin fonts folder {Dir} yielded no usable font families", fontsDir);
            }
            else
            {
                _logger.LogInformation("Skin fonts loaded from {Dir}: {Families}", fontsDir, string.Join(", ", _skinFontFamilies));
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load skin fonts from {Directory}", fontsDir);
        }
    }

    private static Uri DirectoryFileUri(string directory) =>
        new UriBuilder
        {
            Scheme = Uri.UriSchemeFile,
            Host = string.Empty,
            Path = directory
        }.Uri;

    // Maps each declared surface to the palette brush(es) it drives. Window is the outermost backdrop; card is
    // the SectionPanel fill; panel is the shorthand for every panel surface — the general panel brush plus all
    // three shell frames — while editor/tabs/transport target one frame each. The frame-specific surfaces are
    // yielded after panel so, when both are set, they win on the shared key (last write per key wins).
    private static IEnumerable<(SkinSurface Surface, string BrushKey)> EnumerateSurfaces(SkinSurfaces surfaces)
    {
        if (surfaces.Window is { } window)
        {
            yield return (window, "MainWindowBackgroundBrush");
        }

        if (surfaces.Panel is { } panel)
        {
            yield return (panel, "PanelBackgroundBrush");
            yield return (panel, "MainWindowEditorBackgroundBrush");
            yield return (panel, "MainWindowTabAreaBackgroundBrush");
            yield return (panel, "MainWindowTransportBackgroundBrush");
        }

        if (surfaces.Editor is { } editor)
        {
            yield return (editor, "MainWindowEditorBackgroundBrush");
        }

        if (surfaces.Tabs is { } tabs)
        {
            yield return (tabs, "MainWindowTabAreaBackgroundBrush");
        }

        if (surfaces.Transport is { } transport)
        {
            yield return (transport, "MainWindowTransportBackgroundBrush");
        }

        if (surfaces.Card is { } card)
        {
            yield return (card, "SectionPanelBackgroundBrush");
        }
    }

    // Repaints each image-less surface's fill per variant: a surface Colour sets the base outright, then
    // Opacity < 1 scales the resulting alpha so whatever is painted behind it (a tiled window backdrop) shows
    // through. Set absolutely from the resolved base, so re-applying on an accent change never compounds.
    private void ApplySurfaceColours(Application app, SkinDefinition? definition, HashSet<(ThemeVariant Variant, string Key)> tracked)
    {
        if (definition?.Surfaces is not { } surfaces)
        {
            return;
        }

        foreach (var (surface, brushKey) in EnumerateSurfaces(surfaces))
        {
            var opacity = Math.Clamp(surface.Opacity, 0.0, 1.0);
            foreach (var variant in SkinVariants)
            {
                // A variant that paints an image here isn't touched — the image replaces the fill outright.
                if (ResolveSurfaceImage(surface, variant) is not null)
                {
                    continue;
                }

                // Nothing to do for a variant with neither a fill colour nor a fade.
                var hasColour = TryResolveSurfaceColour(surface, variant, out var surfaceColour);
                if (!hasColour && opacity >= 1.0)
                {
                    continue;
                }

                var id = (variant, brushKey);
                if (!_brushDefaults.ContainsKey(id)
                    && app.TryGetResource(brushKey, variant, out var existing)
                    && existing is SolidColorBrush brush)
                {
                    _brushDefaults[id] = brush.Color;
                }

                // The fade starts from: this surface's own colour, else a colours-section override on the same
                // key, else the pristine brush.
                var baseColor = hasColour ? surfaceColour : ResolveColourOverrideBase(definition, variant, brushKey, id);
                var faded = opacity >= 1.0
                    ? baseColor
                    : Color.FromArgb((byte)Math.Round(baseColor.A * opacity), baseColor.R, baseColor.G, baseColor.B);
                AccentColourService.SetBrush(app, variant, brushKey, faded);
                tracked.Add(id);
            }
        }
    }

    // The base a fade falls back to when the surface names no colour of its own: a colours-section override on
    // the same key if the skin set one, else the pristine.
    private Color ResolveColourOverrideBase(SkinDefinition definition, ThemeVariant variant, string brushKey, (ThemeVariant, string) id)
    {
        var overrides = variant == ThemeVariant.Light ? definition.Colours?.Light : definition.Colours?.Dark;
        if (overrides is not null
            && overrides.TryGetValue(brushKey, out var value)
            && TryResolveColour(value, _currentAccent, out var overridden))
        {
            return overridden;
        }

        return _brushDefaults.TryGetValue(id, out var pristine) ? pristine : default;
    }

    // A surface can carry a per-variant fill colour (colour.light / colour.dark), either of which may be
    // omitted; the literal "accent" resolves to the live accent. An invalid value is warned and treated as unset.
    private bool TryResolveSurfaceColour(SkinSurface surface, ThemeVariant variant, out Color color)
    {
        var value = variant == ThemeVariant.Light ? surface.Colour?.Light
            : variant == ThemeVariant.Dark ? surface.Colour?.Dark
            : null;

        if (value is null)
        {
            color = default;
            return false;
        }

        if (!TryResolveColour(value, _currentAccent, out color))
        {
            _logger.LogWarning("Skin surface colour '{Value}' is not a valid colour; ignored", value);
            return false;
        }

        return true;
    }

    // A surface can carry a per-variant image (ImageLight/ImageDark), each falling back to the shared Image.
    private static string? ResolveSurfaceImage(SkinSurface surface, ThemeVariant variant) =>
        variant == ThemeVariant.Light ? surface.ImageLight ?? surface.Image
        : variant == ThemeVariant.Dark ? surface.ImageDark ?? surface.Image
        : surface.Image;

    // Watch the app's actual theme variant once, so a light/dark toggle re-picks the variant's surface image.
    private void EnsureVariantWatch(Application app)
    {
        if (_watchingVariant)
        {
            return;
        }

        app.ActualThemeVariantChanged += OnActualThemeVariantChanged;
        _watchingVariant = true;
    }

    private void OnActualThemeVariantChanged(object? sender, EventArgs e)
    {
        if (Application.Current is { } app && _activeDefinition is not null)
        {
            ApplySurfaceImages(app, _activeDefinition, _activeSkinFolder);
        }
    }

    // A surface image replaces its brush entry with a (tiled) ImageBrush loaded from the skin folder — an
    // ImageBrush can't be an in-place mutation. The entry is app-root (variant-independent), so the image for
    // the *current* variant is chosen here and re-chosen by OnActualThemeVariantChanged on a light/dark toggle.
    // Restored by removing the app-level override on switch.
    private void ApplySurfaceImages(Application app, SkinDefinition? definition, string? skinFolder)
    {
        var variant = app.ActualThemeVariant;
        var newImageKeys = new HashSet<string>(StringComparer.Ordinal);
        if (definition?.Surfaces is { } surfaces && skinFolder is not null)
        {
            foreach (var (surface, brushKey) in EnumerateSurfaces(surfaces))
            {
                if (ResolveSurfaceImage(surface, variant) is not { } relativePath)
                {
                    continue;
                }

                var background = TryResolveSurfaceColour(surface, variant, out var colour) ? colour : (Color?)null;
                if (TryLoadSurfaceImage(skinFolder, relativePath, surface, background) is { } imageBrush)
                {
                    app.Resources[brushKey] = imageBrush;
                    newImageKeys.Add(brushKey);
                }
            }
        }

        RestoreUntouched(_activeImageKeys, newImageKeys, key => app.Resources.Remove(key));
        _activeImageKeys = newImageKeys;
    }

    private ImageBrush? TryLoadSurfaceImage(string skinFolder, string relativePath, SkinSurface surface, Color? background)
    {
        var path = Path.Combine(skinFolder, relativePath);
        if (!File.Exists(path))
        {
            _logger.LogWarning("Skin surface image '{Path}' was not found; skipped", path);
            return null;
        }

        try
        {
            var bitmap = new Bitmap(path);
            var opacity = Math.Clamp(surface.Opacity, 0.0, 1.0);

            // A surface that names *both* a colour and an image paints the colour behind the image, so a
            // semi-transparent texture (or a low opacity) reveals the colour rather than the window backdrop.
            // The consumers bind a single brush, so the two layers can't be stacked in XAML — composite them
            // into one opaque bitmap here, baking the image's fade in so the outer brush stays fully opaque.
            // A flat colour tiles/stretches losslessly, so compositing at the image's native pixel size is
            // correct for both the tiled and stretched paths below.
            var source = bitmap;
            var brushOpacity = opacity;
            if (background is { } colour)
            {
                var cell = new Rect(0, 0, bitmap.PixelSize.Width, bitmap.PixelSize.Height);
                var composite = new RenderTargetBitmap(bitmap.PixelSize);
                using (var ctx = composite.CreateDrawingContext())
                {
                    ctx.DrawRectangle(new SolidColorBrush(colour), null, cell);
                    ctx.DrawRectangle(new ImageBrush(bitmap)
                    {
                        Stretch = Stretch.Fill,
                        Opacity = opacity
                    }, null, cell);
                }

                source = composite;
                brushOpacity = 1.0;
            }

            var brush = new ImageBrush(source)
            {
                Opacity = brushOpacity
            };
            if (surface.Tile)
            {
                // Fill (not None) makes each cell fully covered regardless of the image's DPI or the display
                // scale, so tiles never leave a transparent gap; the cell is the image's own pixel size, so a
                // square texture tiles 1:1 without distortion.
                brush.TileMode = TileMode.Tile;
                brush.Stretch = Stretch.Fill;
                brush.DestinationRect = new RelativeRect(
                    0, 0, bitmap.PixelSize.Width, bitmap.PixelSize.Height, RelativeUnit.Absolute);
            }
            else
            {
                brush.Stretch = Stretch.UniformToFill;
            }

            return brush;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load skin surface image '{Path}'; skipped", path);
            return null;
        }
    }

    // A skin border sets app-root resources the shell's OrnamentFrame panels bind via DynamicResource: two
    // sizes/one gap/one padding as plain values, and the corner / edge / accent outlines parsed from SVG path
    // data into Geometry. Absent fields leave the resource unset, so the frame falls back to its plain default.
    // Restored (like surface images) by removing the app-level entry on switch.
    private void ApplyBorder(Application app, SkinDefinition? definition)
    {
        var newKeys = new HashSet<string>(StringComparer.Ordinal);
        if (definition?.Border is { } border)
        {
            SetGeometryResource(app, "AurenaOrnamentCornerGeometry", border.Corner, newKeys);
            SetGeometryResource(app, "AurenaOrnamentEdgeGeometry", border.Edge, newKeys);
            SetGeometryResource(app, "AurenaOrnamentCornerAccentGeometry", border.Accent, newKeys);
            SetValueResource(app, "AurenaOrnamentCornerSize", border.CornerSize, newKeys);
            SetValueResource(app, "AurenaOrnamentEdgeSize", border.EdgeSize, newKeys);
            SetValueResource(app, "AurenaOrnamentBorderGap", border.Gap, newKeys);
            SetValueResource(app, "AurenaOrnamentPadding", border.Padding is { } pad ? new Thickness(pad) : null, newKeys);
        }

        RestoreUntouched(_activeBorderKeys, newKeys, key => app.Resources.Remove(key));
        _activeBorderKeys = newKeys;
    }

    // A skin's gridArtworkOpacity (0..1) becomes AurenaGridArtworkOpacity, the opacity the CollectionTile
    // template paints every media grid's artwork at. Always set (rather than removed on absence) because the
    // fully-opaque default lives in the same app resource dictionary — an unset skin resolves to 1.
    private static void ApplyGridArtwork(Application app, SkinDefinition? definition)
    {
        app.Resources[GridArtworkOpacityKey] = Math.Clamp(definition?.GridArtworkOpacity ?? 1.0, 0.0, 1.0);
    }

    // A skin's fonts.sizes block overrides the typography tokens — the size analogue of the colours block,
    // grouped by face: sizes.default role sizes drive the <Role>TextRegular tokens, sizes.mono the
    // <Role>TextMono tokens (so a role like "body" needs no family suffix in the skin). Each token is an
    // app-root x:Double consumed via DynamicResource, so setting it reflows live; an unknown role is warned and
    // skipped. The pristine default is captured once and re-set on a switch to a skin that leaves it alone.
    private void ApplyFontSizes(Application app, SkinDefinition? definition)
    {
        var newKeys = new HashSet<string>(StringComparer.Ordinal);
        if (definition?.Fonts is { } fonts)
        {
            ApplyFaceSizes(app, fonts.Default?.Sizes, "TextRegular", newKeys);
            ApplyFaceSizes(app, fonts.Mono?.Sizes, "TextMono", newKeys);
        }

        RestoreUntouched(_activeFontSizeKeys, newKeys, key =>
        {
            if (_fontSizeDefaults.TryGetValue(key, out var original))
            {
                app.Resources[key] = original;
            }
        });
        _activeFontSizeKeys = newKeys;
    }

    // Maps each "role → px" entry of one face onto its <Role><faceSuffix> app token (e.g. body → BodyTextMono).
    private void ApplyFaceSizes(Application app, Dictionary<string, double>? roles, string faceSuffix, HashSet<string> tracked)
    {
        if (roles is null)
        {
            return;
        }

        foreach (var (role, value) in roles)
        {
            if (string.IsNullOrWhiteSpace(role))
            {
                continue;
            }

            var key = $"{char.ToUpperInvariant(role[0])}{role[1..]}{faceSuffix}";
            if (!app.TryGetResource(key, null, out var existing) || existing is not double current)
            {
                _logger.LogWarning("Skin font size role '{Role}' ({Key}) is not a known typography token; skipped", role, key);
                continue;
            }

            if (!_fontSizeDefaults.ContainsKey(key))
            {
                _fontSizeDefaults[key] = current;
            }

            app.Resources[key] = value;
            tracked.Add(key);
        }
    }

    private void SetGeometryResource(Application app, string key, string? pathData, HashSet<string> tracked)
    {
        if (string.IsNullOrWhiteSpace(pathData))
        {
            return;
        }

        try
        {
            app.Resources[key] = Geometry.Parse(pathData);
            tracked.Add(key);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Skin border path for '{Key}' is not valid geometry; skipped", key);
        }
    }

    private static void SetValueResource(Application app, string key, object? value, HashSet<string> tracked)
    {
        if (value is null)
        {
            return;
        }

        app.Resources[key] = value;
        tracked.Add(key);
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

// How a skin's manifest resolved: applied, absent (fall back to Default), or present but invalid.
internal enum SkinLoadOutcome
{
    Loaded,
    Missing,
    Malformed
}