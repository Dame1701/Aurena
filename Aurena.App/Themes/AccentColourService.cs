// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace Aurena.Themes;

/// <summary>
///     Reads the desktop-environment accent colour (currently KDE/kdeglobals) and
///     overrides the Semi.Avalonia semantic primary-colour brushes.
///     Each Semi primary key (SemiColorPrimary and its scale) is a live
///     <see cref="SolidColorBrush" /> in Semi's token palette; control templates reference
///     those brush instances directly — some via DynamicResource, some via a one-time
///     StaticResource alias (e.g. the slider fill's SliderTrackForeground). Mutating each
///     brush's Color in place — rather than replacing a dictionary entry — is therefore the
///     only thing that updates every consumer (static aliases included) immediately, with no
///     restart. <see cref="ApplyAccentColour" /> covers all theme variants in one call.
/// </summary>
public static class AccentColourService
{
    /// <summary>
    ///     Accent applied for the "system" source when no platform accent can be read
    ///     (e.g. on macOS / non-KDE desktops). Matches the swatch default the themes editor shows.
    /// </summary>
    public static readonly Color DefaultAccent = Colors.CornflowerBlue;

    // ── Public API ────────────────────────────────────────────────────────────

    /// <summary>
    ///     Detects a platform accent colour and, if found, applies it.
    ///     Returns true when an accent was successfully applied.
    /// </summary>
    public static bool TryApplyPlatformAccent(Application app)
    {
        var accent = TryReadKdeAccentColour();
        if (accent is null)
        {
            return false;
        }

        ApplyAccentColour(app, accent.Value);
        return true;
    }

    /// <summary>
    ///     Applies an explicit colour as the application accent by mutating the live Semi
    ///     primary-scale brushes (and Aurena's accent-derived selection brushes) in place,
    ///     for every theme variant.  Must be called after AvaloniaXamlLoader.Load().
    /// </summary>
    public static void ApplyAccentColour(Application app, Color accent)
    {
        // Semi maps ThemeVariant.Default and .Light onto its light palette and .Dark onto its
        // dark palette — each a distinct set of brush instances, so all three are updated.
        ApplyScale(app, ThemeVariant.Default, accent, true);
        ApplyScale(app, ThemeVariant.Light, accent, true);
        ApplyScale(app, ThemeVariant.Dark, accent, false);
    }

    private static void ApplyScale(Application app, ThemeVariant variant, Color accent, bool isLight)
    {
        var s = BuildScale(accent, isLight);

        SetBrush(app, variant, "SemiColorPrimary", s[3]);
        SetBrush(app, variant, "SemiColorPrimaryPointerover", s[4]);
        SetBrush(app, variant, "SemiColorPrimaryActive", s[5]);
        SetBrush(app, variant, "SemiColorPrimaryDisabled", s[2]);
        SetBrush(app, variant, "SemiColorPrimaryLight", s[0]);
        SetBrush(app, variant, "SemiColorPrimaryLightPointerover", s[1]);
        SetBrush(app, variant, "SemiColorPrimaryLightActive", s[2]);
        SetBrush(app, variant, "SemiColorFocusBorder", s[3]);
        SetBrush(app, variant, "SemiColorLink", s[3]);
        SetBrush(app, variant, "SemiColorLinkPointerover", s[4]);
        SetBrush(app, variant, "SemiColorLinkActive", s[5]);

        // Aurena's own ListBox selection brushes, derived from the same accent.
        var (sel, selHover) = BuildListBoxSelectionColors(accent, isLight);

        // Hover: the accent itself at ~50% alpha. Translucent so an alternate row's tint
        // shows through, and the same colour reads correctly over both light and dark.
        var hover = Color.FromArgb(0x80, accent.R, accent.G, accent.B);

        SetBrush(app, variant, "ListBoxSelectedBrush", sel);
        SetBrush(app, variant, "ListBoxSelectedPointerOverBrush", selHover);
        SetBrush(app, variant, "ListBoxHoverBrush", hover);
    }

    /// <summary>
    ///     Mutates the live brush registered under <paramref name="key" /> for the given theme
    ///     variant in place, so StaticResource aliases (e.g. the slider fill) and DynamicResource
    ///     consumers repaint without a restart. No-op if the key resolves to no SolidColorBrush.
    ///     Shared with the skin service, which drives the same in-place mutation over the whole palette.
    /// </summary>
    internal static void SetBrush(Application app, ThemeVariant variant, string key, Color color)
    {
        if (app.TryGetResource(key, variant, out var existing) && existing is SolidColorBrush brush)
        {
            brush.Color = color;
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
    ///     Reads the KDE <c>AccentColor</c> key from ~/.config/kdeglobals.
    ///     Returns null on non-KDE systems or if the key is absent.
    /// </summary>
    public static Color? TryReadKdeAccentColour()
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