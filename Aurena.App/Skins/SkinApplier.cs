// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Skins;
using Aurena.Themes;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Microsoft.Extensions.Logging;

namespace Aurena.Skins;

// The derived layout/appearance state an applied skin exposes to the shell (read back off ISkinService).
internal readonly record struct SkinApplyResult(
    bool TransportAtTop,
    bool EditorOnRight,
    double? CollapsedEditorWidth,
    double SkinUiScale,
    Color? SkinAccent,
    bool SkinSupportsLight,
    bool SkinSupportsDark);

// Applies one skin definition to the live Avalonia Application: colours reuse AccentColourService.SetBrush
// (in-place brush mutation) over the whole palette; fonts and image backgrounds replace the App resource entry
// (a FontFamily / ImageBrush can't be mutated in place). Owns the pristine-default capture and the per-category
// "what this skin changed" sets, so switching skin (or back to Default) restores anything the previous skin
// touched. Deliberately the single home for that restore-tracking bookkeeping.
internal sealed class SkinApplier(ILogger<SkinApplier> logger) : IDisposable
{
    private const string GridArtworkOpacityKey = "AurenaGridArtworkOpacity";

    // Phase 1 is bundled-only: a skin may name one of the families the app ships. family → font source.
    private static readonly IReadOnlyDictionary<string, string> BundledFonts =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Inter"] = "Assets/Inter.ttf#Inter",
            ["IBM Plex Mono"] = "Assets/IBMPlexMono-Light.ttf#IBM Plex Mono Light"
        };

    private static readonly Uri AssemblyBaseUri = new("avares://Aurena.App/");

    // The active skin's fonts/ folder is registered under this collection key; a skin font family is then
    // referenced as "fonts:AurenaSkinFonts#Family". Re-registered per apply (one skin active at a time).
    private static readonly Uri SkinFontCollectionKey = new("fonts:AurenaSkinFonts");

    // Surface opacity is variant-independent, but each variant owns its own brush instance, so both are set.
    private static readonly ThemeVariant[] SkinVariants = [ThemeVariant.Light, ThemeVariant.Dark];

    // The resource each shell frame reads its OrnamentStyle from, and the per-panel override that feeds it.
    private static readonly (string Key, Func<SkinBorders?, SkinBorder?> Panel)[] OrnamentPanels =
    [
        ("AurenaTransportOrnament", borders => borders?.Transport),
        ("AurenaEditorOrnament", borders => borders?.Editor),
        ("AurenaTabsOrnament", borders => borders?.Tabs)
    ];

    // Pristine values captured the first time each key/font is overridden (before the skin touches it).
    private readonly Dictionary<(ThemeVariant Variant, string Key), Color> _brushDefaults = new();
    private readonly Dictionary<string, FontFamily> _fontDefaults = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _fontSizeDefaults = new(StringComparer.Ordinal);

    private readonly Dictionary<string, Bitmap?> _borderBitmaps = new(StringComparer.Ordinal);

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
    private Color _currentAccent = AccentColourService.DefaultAccent;

    // Family names loaded from the active skin's fonts/ folder, so ApplyFont knows to reference the skin
    // collection rather than a shipped family.
    private HashSet<string> _skinFontFamilies = new(StringComparer.OrdinalIgnoreCase);

    // Surface images live at app-root (one entry per brush key, variant-independent), so a light/dark toggle
    // needs the variant-appropriate image re-applied by hand — we watch the app's actual variant to do so.
    private bool _watchingVariant;

    public void Dispose()
    {
        if (_watchingVariant && Application.Current is { } app)
        {
            app.ActualThemeVariantChanged -= OnActualThemeVariantChanged;
            _watchingVariant = false;
        }
    }

    // Applies the definition and returns the derived layout/appearance state the shell reads back. Defaults are
    // captured lazily the first time a key is touched, so switching skin (or back to Default) restores anything
    // the previous skin changed.
    public SkinApplyResult Apply(Application app, SkinDefinition? definition, string? skinFolder)
    {
        _activeDefinition = definition;
        _activeSkinFolder = skinFolder;
        _currentAccent = ReadLiveAccent(app);
        var skinAccent = ParseAccent(definition);
        var (supportsLight, supportsDark) = ResolveSupportedModes(definition);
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
        _borderBitmaps.Clear();
        ApplyBorder(app, definition, skinFolder);
        ApplyGridArtwork(app, definition);
        ApplyFontSizes(app, definition);

        return new SkinApplyResult(
            string.Equals(definition?.Layout?.TransportPosition, "top", StringComparison.OrdinalIgnoreCase),
            string.Equals(definition?.Layout?.EditorSide, "right", StringComparison.OrdinalIgnoreCase),
            definition?.Layout?.CollapsedEditorWidth,
            definition?.Fonts?.UiScale ?? 1.0,
            skinAccent,
            supportsLight,
            supportsDark);
    }

    // Re-applies the active skin's colour overlay on top of a freshly-set accent. "accent"-labelled values
    // resolve to the new accent so they track it without re-parsing the file.
    public void ReapplyOverlay(Application app, Color accent)
    {
        _currentAccent = accent;
        ApplyColourLayer(app, _activeDefinition);
        ApplyBorder(app, _activeDefinition, _activeSkinFolder); // border brushes may be "accent"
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

        SyncPopupSurface(app);
    }

    // Popup menus and flyouts render on a translucent copy of the panel colour (PanelBackgroundTranslucentBrush,
    // consumed by Themes/Controls/ContextMenu.axaml). The panel colour is itself overridden per skin above, so
    // the translucent copy is re-derived here from whatever PanelBackgroundBrush ended up as — otherwise a skin
    // (e.g. Ember) repaints the panels but the popups keep the pristine grey. The opacity is the tunable
    // PopupSurfaceOpacity palette resource (not a hardcoded constant), so the see-through level is edited in one
    // discoverable place; the live panel alpha is scaled by it, so an opaque panel yields exactly that opacity
    // and an already-faded skin panel stays proportionally see-through.
    //
    // The ComboBox dropdown is the same idea but a different surface: its background/border come from Semi's own
    // ComboBoxPopupBackground / ComboBoxPopupBorderBrush keys (template-local DynamicResources a style can't
    // override), so we recolour those keys in place — the same live-brush mutation AccentColourService uses for
    // the Semi accent — to the identical faded panel + divider tones, so a dropdown matches the flyouts.
    private static void SyncPopupSurface(Application app)
    {
        var opacity = app.TryGetResource("PopupSurfaceOpacity", ThemeVariant.Default, out var value)
                      && value is double configured
            ? Math.Clamp(configured, 0.0, 1.0)
            : 0.8;

        foreach (var variant in SkinVariants)
        {
            if (app.TryGetResource("PanelBackgroundBrush", variant, out var existing)
                && existing is SolidColorBrush panel)
            {
                var faded = Color.FromArgb(
                    (byte)Math.Round(panel.Color.A * opacity),
                    panel.Color.R, panel.Color.G, panel.Color.B);
                AccentColourService.SetBrush(app, variant, "PanelBackgroundTranslucentBrush", faded);
                AccentColourService.SetBrush(app, variant, "ComboBoxPopupBackground", faded);
            }

            if (app.TryGetResource("DividerForegroundBrush", variant, out var dividerValue)
                && dividerValue is SolidColorBrush divider)
            {
                AccentColourService.SetBrush(app, variant, "ComboBoxPopupBorderBrush", divider.Color);
            }
        }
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
            if (!SkinService.TryResolveColour(value, _currentAccent, out var color))
            {
                logger.LogWarning("Skin colour '{Key}' has an invalid value '{Value}'; skipped", key, value);
                continue;
            }

            if (!app.TryGetResource(key, variant, out var existing) || existing is not SolidColorBrush brush)
            {
                logger.LogWarning("Skin colour key '{Key}' is not a known palette brush; skipped", key);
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

        logger.LogWarning("Skin accent '{Accent}' is not a valid colour; ignored", definition.Accent);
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
            foreach (var (surface, _) in EnumerateSurfaces(surfaces, definition.Colours))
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
            logger.LogWarning("Skin font '{Family}' is neither in the skin's fonts folder nor a shipped family; ignored", family);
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
                logger.LogWarning("Skin fonts folder {Dir} yielded no usable font families", fontsDir);
            }
            else
            {
                logger.LogInformation("Skin fonts loaded from {Dir}: {Families}", fontsDir, string.Join(", ", _skinFontFamilies));
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to load skin fonts from {Directory}", fontsDir);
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
    private static IEnumerable<(SkinSurface Surface, string BrushKey)> EnumerateSurfaces(SkinSurfaces surfaces, SkinColours? colours)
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

        if (surfaces.Dialog is { } dialog)
        {
            yield return (OpaqueDialogSurface(dialog, colours), "AurenaWindowDialogBackgroundBrush");
        }
    }

    // A dialog is a transparent window (so it can cast its own shadow), so its fill must be opaque or the desktop
    // shows through it. A plain colour ignores opacity. An image is laid over a solid colour, the skin's own or
    // else its panel or window colour for that variant, so opacity only fades the image towards that colour. A
    // variant the skin doesn't style gets no fallback, so a dark-only skin doesn't become light-capable.
    internal static SkinSurface OpaqueDialogSurface(SkinSurface dialog, SkinColours? colours)
    {
        var hasImage = (dialog.Image ?? dialog.ImageLight ?? dialog.ImageDark) is not null;
        return new SkinSurface
        {
            Image = dialog.Image,
            ImageLight = dialog.ImageLight,
            ImageDark = dialog.ImageDark,
            Tile = dialog.Tile,
            Colour = new SkinSurfaceColour
            {
                Light = dialog.Colour?.Light ?? PaletteFill(colours?.Light),
                Dark = dialog.Colour?.Dark ?? PaletteFill(colours?.Dark)
            },
            Opacity = hasImage ? dialog.Opacity : null
        };

        static string? PaletteFill(Dictionary<string, string>? palette) =>
            palette?.GetValueOrDefault("PanelBackgroundBrush") ?? palette?.GetValueOrDefault("MainWindowBackgroundBrush");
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

        foreach (var (surface, brushKey) in EnumerateSurfaces(surfaces, definition.Colours))
        {
            foreach (var variant in SkinVariants)
            {
                // A variant that paints an image here isn't touched — the image replaces the fill outright.
                if (ResolveSurfaceImage(surface, variant) is not null)
                {
                    continue;
                }

                var opacity = ResolveSurfaceOpacity(surface, variant);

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
            && SkinService.TryResolveColour(value, _currentAccent, out var overridden))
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

        if (!SkinService.TryResolveColour(value, _currentAccent, out color))
        {
            logger.LogWarning("Skin surface colour '{Value}' is not a valid colour; ignored", value);
            return false;
        }

        return true;
    }

    // A surface can carry a per-variant image (ImageLight/ImageDark), each falling back to the shared Image.
    private static string? ResolveSurfaceImage(SkinSurface surface, ThemeVariant variant) =>
        variant == ThemeVariant.Light ? surface.ImageLight ?? surface.Image
        : variant == ThemeVariant.Dark ? surface.ImageDark ?? surface.Image
        : surface.Image;

    // A surface's opacity for one variant, clamped to 0..1; a variant the skin leaves out is fully opaque.
    internal static double ResolveSurfaceOpacity(SkinSurface surface, ThemeVariant variant) =>
        Math.Clamp((variant == ThemeVariant.Light ? surface.Opacity?.Light : surface.Opacity?.Dark) ?? 1.0, 0.0, 1.0);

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
            foreach (var (surface, brushKey) in EnumerateSurfaces(surfaces, definition.Colours))
            {
                if (ResolveSurfaceImage(surface, variant) is not { } relativePath)
                {
                    continue;
                }

                var background = TryResolveSurfaceColour(surface, variant, out var colour) ? colour : (Color?)null;
                var opacity = ResolveSurfaceOpacity(surface, variant);
                if (TryLoadSurfaceImage(skinFolder, relativePath, surface.Tile, opacity, background) is { } imageBrush)
                {
                    app.Resources[brushKey] = imageBrush;
                    newImageKeys.Add(brushKey);
                }
            }
        }

        RestoreUntouched(_activeImageKeys, newImageKeys, key => app.Resources.Remove(key));
        _activeImageKeys = newImageKeys;
    }

    private ImageBrush? TryLoadSurfaceImage(string skinFolder, string relativePath, bool tile, double opacity, Color? background)
    {
        var path = Path.Combine(skinFolder, relativePath);
        if (!File.Exists(path))
        {
            logger.LogWarning("Skin surface image '{Path}' was not found; skipped", path);
            return null;
        }

        try
        {
            var bitmap = new Bitmap(path);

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
            if (tile)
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
            logger.LogWarning(ex, "Failed to load skin surface image '{Path}'; skipped", path);
            return null;
        }
    }

    // A skin border becomes one OrnamentStyle resource per shell frame (the panel's own `borders` entry layered
    // over the shared `border`), which the frames bind via DynamicResource. Absent = the resource is unset, so the
    // frame draws its plain default. Restored (like surface images) by removing the app-level entry on switch.
    private void ApplyBorder(Application app, SkinDefinition? definition, string? skinFolder)
    {
        var newKeys = new HashSet<string>(StringComparer.Ordinal);
        if (definition is not null)
        {
            var builder = new OrnamentStyleBuilder(logger, _currentAccent, skinFolder, LoadBorderBitmap);
            foreach (var (key, panel) in OrnamentPanels)
            {
                if (SkinBorder.Layer(panel(definition.Borders), definition.Border) is { } border)
                {
                    app.Resources[key] = builder.Build(border);
                    newKeys.Add(key);
                }
            }
        }

        RestoreUntouched(_activeBorderKeys, newKeys, key => app.Resources.Remove(key));
        _activeBorderKeys = newKeys;
    }

    // Border images are shared across the three frames and across accent rebuilds, so each file loads once per apply.
    private Bitmap? LoadBorderBitmap(string path)
    {
        if (_borderBitmaps.TryGetValue(path, out var cached))
        {
            return cached;
        }

        Bitmap? bitmap = null;
        if (!File.Exists(path))
        {
            logger.LogWarning("Skin border image '{Path}' was not found; skipped", path);
        }
        else
        {
            try
            {
                bitmap = new Bitmap(path);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to load skin border image '{Path}'; skipped", path);
            }
        }

        return _borderBitmaps[path] = bitmap;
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
                logger.LogWarning("Skin font size role '{Role}' ({Key}) is not a known typography token; skipped", role, key);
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