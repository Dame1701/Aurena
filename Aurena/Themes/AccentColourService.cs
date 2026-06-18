// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Semi.Avalonia;

namespace Aurena.Themes;

/// <summary>
///     Reads the desktop-environment accent colour (currently KDE/kdeglobals) and
///     overrides the 11 Semi.Avalonia semantic primary-colour resource keys.
///     Avalonia's Application.TryGetResource checks Application.Styles BEFORE
///     Application.Resources, and searches styles in forward order (first match wins).
///     The override Styles entry must therefore be inserted at position 0, before
///     SemiTheme, so it is resolved first.
///     ThemeDictionaries inside the override Styles.Resources handle Light/Dark
///     automatically — no need to react to theme changes manually.
///     Call <see cref="TryApplyPlatformAccent" /> or <see cref="ApplyAccentColor" />
///     once from App.Initialize(), after AvaloniaXamlLoader.Load().
/// </summary>
public static class AccentColourService
{
    // ── Public API ────────────────────────────────────────────────────────────

    /// <summary>
    ///     Detects a platform accent colour and, if found, applies it.
    ///     Returns true when an accent was successfully applied.
    /// </summary>
    public static bool TryApplyPlatformAccent(Application app)
    {
        var accent = TryReadKdeAccentColor();
        if (accent is null)
        {
            return false;
        }

        ApplyAccentColor(app, accent.Value);
        return true;
    }

    /// <summary>
    ///     Applies an explicit colour as the application accent by directly mutating
    ///     SemiTheme's ThemeDictionaries.  Must be called after AvaloniaXamlLoader.Load().
    /// </summary>
    public static void ApplyAccentColor(Application app, Color accent)
    {
        var lightScale = BuildScale(accent, true);
        var darkScale = BuildScale(accent, false);

        var semiTheme = app.Styles.OfType<SemiTheme>().FirstOrDefault();
        if (semiTheme?.Resources is not ResourceDictionary rd)
        {
            return;
        }

        // Semi stores LightScheme under ThemeVariant.Default, DarkScheme under ThemeVariant.Dark.
        ResourceDictionary? darkDict = null;
        ResourceDictionary? lightDict = null;

        if (rd.ThemeDictionaries.TryGetValue(ThemeVariant.Dark, out var darkProvider)
            && darkProvider is ResourceDictionary dd)
        {
            darkDict = dd;
            ApplyToDictionary(darkDict, darkScale);
        }

        if (rd.ThemeDictionaries.TryGetValue(ThemeVariant.Default, out var lightProvider)
            && lightProvider is ResourceDictionary ld)
        {
            lightDict = ld;
            ApplyToDictionary(lightDict, lightScale);
        }

        // Inject muted accent colours for Aurena's ListBox selection brushes directly
        // into the Semi dicts (already in hand) so DynamicResource lookup finds them.
        var (darkSel, darkSelHover) = BuildListBoxSelectionColors(accent, false);
        var (lightSel, lightSelHover) = BuildListBoxSelectionColors(accent, true);

        // Hover: the accent itself at ~50% alpha. Translucent so an alternate row's tint
        // shows through, and the same colour reads correctly over both light and dark.
        var hover = Color.FromArgb(0x80, accent.R, accent.G, accent.B);

        if (darkDict is not null)
        {
            SetBrush(darkDict, "AurenaListBoxSelectedBrush", darkSel);
            SetBrush(darkDict, "AurenaListBoxSelectedPointerOverBrush", darkSelHover);
            SetBrush(darkDict, "AurenaListBoxHoverBrush", hover);
        }

        if (lightDict is not null)
        {
            SetBrush(lightDict, "AurenaListBoxSelectedBrush", lightSel);
            SetBrush(lightDict, "AurenaListBoxSelectedPointerOverBrush", lightSelHover);
            SetBrush(lightDict, "AurenaListBoxHoverBrush", hover);
        }
    }

    private static void ApplyToDictionary(ResourceDictionary d, Color[] s)
    {
        SetBrush(d, "SemiColorPrimary", s[3]);
        SetBrush(d, "SemiColorPrimaryPointerover", s[4]);
        SetBrush(d, "SemiColorPrimaryActive", s[5]);
        SetBrush(d, "SemiColorPrimaryDisabled", s[2]);
        SetBrush(d, "SemiColorPrimaryLight", s[0]);
        SetBrush(d, "SemiColorPrimaryLightPointerover", s[1]);
        SetBrush(d, "SemiColorPrimaryLightActive", s[2]);
        SetBrush(d, "SemiColorFocusBorder", s[3]);
        SetBrush(d, "SemiColorLink", s[3]);
        SetBrush(d, "SemiColorLinkPointerover", s[4]);
        SetBrush(d, "SemiColorLinkActive", s[5]);
    }

    /// <summary>
    ///     Updates an existing SolidColorBrush's Color in-place (so StaticResource references
    ///     update) or creates a new entry if the key is not yet present.
    /// </summary>
    private static void SetBrush(ResourceDictionary d, string key, Color color)
    {
        if (d.TryGetResource(key, null, out var existing) && existing is SolidColorBrush brush)
        {
            brush.Color = color;
        }
        else
        {
            d[key] = new SolidColorBrush(color);
        }
    }

    /// <summary>
    ///     Builds a pair of selection/hover colours derived from the accent:
    ///     same hue, reduced saturation, very dark (dark mode) or very light (light mode).
    /// </summary>
    private static (Color selected, Color selectedHover) BuildListBoxSelectionColors(Color accent, bool isLight)
    {
        ColorToHsl(accent, out var h, out var s, out _);

        return isLight
            ? (HslToColor(h, s * 0.35f, 0.87f), HslToColor(h, s * 0.45f, 0.82f))
            : (HslToColor(h, s * 0.50f, 0.18f), HslToColor(h, s * 0.55f, 0.23f));
    }

    // ── Platform readers ──────────────────────────────────────────────────────

    /// <summary>
    ///     Reads AccentColor from ~/.config/kdeglobals.
    ///     Returns null on non-KDE systems or if the key is absent.
    /// </summary>
    public static Color? TryReadKdeAccentColor()
    {
        var path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".config", "kdeglobals");

        if (!File.Exists(path))
        {
            return null;
        }

        string? section = null;
        foreach (var line in File.ReadAllLines(path))
        {
            var t = line.Trim();
            if (t.StartsWith('[') && t.EndsWith(']'))
            {
                section = t[1..^1];
                continue;
            }

            if (!string.Equals(section, "General", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!t.StartsWith("AccentColor=", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var value = t["AccentColor=".Length..];
            var parts = value.Split(',');
            if (parts.Length == 3
                && byte.TryParse(parts[0].Trim(), out var r)
                && byte.TryParse(parts[1].Trim(), out var g)
                && byte.TryParse(parts[2].Trim(), out var b))
            {
                return Color.FromRgb(r, g, b);
            }
        }

        return null;
    }

    // ── Colour scale ─────────────────────────────────────────────────────────

    // 7-slot scale:
    //  [0] very-light bg tint       → SemiColorPrimaryLight
    //  [1] light bg hover           → SemiColorPrimaryLightPointerover
    //  [2] light bg active/disabled → SemiColorPrimaryLightActive / Disabled
    //  [3] primary                  → SemiColorPrimary / Focus / Link
    //  [4] primary hover            → SemiColorPrimaryPointerover / LinkPointerover
    //  [5] primary active           → SemiColorPrimaryActive / LinkActive
    //  [6] (reserved)

    private static Color[] BuildScale(Color accent, bool isLight)
    {
        ColorToHsl(accent, out var h, out var s, out var l);

        if (isLight)
        {
            var p = l;
            return
            [
                HslToColor(h, s * 0.18f, 0.96f),
                HslToColor(h, s * 0.30f, 0.90f),
                HslToColor(h, s * 0.50f, 0.82f),
                HslToColor(h, s, p),
                HslToColor(h, Math.Min(s + 0.05f, 1f), Math.Max(p - 0.08f, 0f)),
                HslToColor(h, Math.Min(s + 0.05f, 1f), Math.Max(p - 0.15f, 0f)),
                default
            ];
        }
        else
        {
            var p = l;
            return
            [
                HslToColor(h, s * 0.18f, 0.96f),
                HslToColor(h, s * 0.30f, 0.90f),
                HslToColor(h, s * 0.50f, 0.80f),
                HslToColor(h, Math.Min(s * 1.05f, 1f), p),
                HslToColor(h, Math.Min(s * 1.05f, 1f), Math.Min(p + 0.07f, 1f)),
                HslToColor(h, s, Math.Min(p + 0.14f, 1f)),
                default
            ];
        }
    }


    // ── HSL helpers ───────────────────────────────────────────────────────────

    private static void ColorToHsl(Color c, out float h, out float s, out float l)
    {
        float r = c.R / 255f, g = c.G / 255f, b = c.B / 255f;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;

        l = (max + min) / 2f;

        if (delta == 0f)
        {
            h = 0f;
            s = 0f;
            return;
        }

        s = delta / (1f - Math.Abs(2f * l - 1f));

        if (max == r)
        {
            h = 60f * ((g - b) / delta % 6f);
        }
        else if (max == g)
        {
            h = 60f * ((b - r) / delta + 2f);
        }
        else
        {
            h = 60f * ((r - g) / delta + 4f);
        }

        if (h < 0f)
        {
            h += 360f;
        }
    }

    private static Color HslToColor(float h, float s, float l)
    {
        s = Math.Clamp(s, 0f, 1f);
        l = Math.Clamp(l, 0f, 1f);

        var c = (1f - MathF.Abs(2f * l - 1f)) * s;
        var x = c * (1f - MathF.Abs(h / 60f % 2f - 1f));
        var m = l - c / 2f;

        float r, g, b;
        if (h < 60f)
        {
            r = c;
            g = x;
            b = 0;
        }
        else if (h < 120f)
        {
            r = x;
            g = c;
            b = 0;
        }
        else if (h < 180f)
        {
            r = 0;
            g = c;
            b = x;
        }
        else if (h < 240f)
        {
            r = 0;
            g = x;
            b = c;
        }
        else if (h < 300f)
        {
            r = x;
            g = 0;
            b = c;
        }
        else
        {
            r = c;
            g = 0;
            b = x;
        }

        return Color.FromRgb(
            (byte)MathF.Round((r + m) * 255f),
            (byte)MathF.Round((g + m) * 255f),
            (byte)MathF.Round((b + m) * 255f));
    }
}