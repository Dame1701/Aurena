// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Audora.Themes;

/// <summary>
///     Reads the desktop-environment accent colour (currently KDE/kdeglobals) and
///     overrides the 11 Semi.Avalonia semantic primary-colour resource keys.
///     Avalonia's Application.TryGetResource checks Application.Styles BEFORE
///     Application.Resources, so the only reliable way to override Semi's palette is
///     to add a Styles entry that is positioned AFTER SemiTheme.  Avalonia resolves
///     styles in reverse order (last = first searched), so the override wins.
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
    ///     Applies an explicit colour as the application accent.
    ///     Inserts a Styles entry at the end of Application.Styles so it takes
    ///     priority over Semi.Avalonia's default blue palette.
    /// </summary>
    public static void ApplyAccentColor(Application app, Color accent)
    {
        var lightScale = BuildScale(accent, true);
        var darkScale = BuildScale(accent, false);

        var overrideStyle = new Styles();
        overrideStyle.Resources.ThemeDictionaries[ThemeVariant.Light] = BuildDictionary(lightScale);
        overrideStyle.Resources.ThemeDictionaries[ThemeVariant.Dark] = BuildDictionary(darkScale);

        // Must be appended AFTER SemiTheme. Avalonia searches app.Styles in
        // reverse, so the last entry is resolved first.
        app.Styles.Add(overrideStyle);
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
            var p = Math.Clamp(l, 0.40f, 0.55f);
            return
            [
                HslToColor(h, s * 0.18f, 0.96f),
                HslToColor(h, s * 0.30f, 0.90f),
                HslToColor(h, s * 0.50f, 0.82f),
                HslToColor(h, s, p),
                HslToColor(h, Math.Min(s + 0.05f, 1f), p - 0.08f),
                HslToColor(h, Math.Min(s + 0.05f, 1f), p - 0.15f),
                default
            ];
        }
        else
        {
            var p = Math.Clamp(l < 0.40f ? l + 0.20f : l, 0.55f, 0.70f);
            return
            [
                HslToColor(h, s * 0.18f, 0.96f),
                HslToColor(h, s * 0.30f, 0.90f),
                HslToColor(h, s * 0.50f, 0.80f),
                HslToColor(h, Math.Min(s * 1.05f, 1f), p),
                HslToColor(h, Math.Min(s * 1.05f, 1f), Math.Min(p + 0.07f, 0.85f)),
                HslToColor(h, s, Math.Min(p + 0.14f, 0.90f)),
                default
            ];
        }
    }

    private static ResourceDictionary BuildDictionary(Color[] s)
    {
        var d = new ResourceDictionary();

        void B(string key, Color c)
        {
            d[key] = new SolidColorBrush(c);
        }

        B("SemiColorPrimary", s[3]);
        B("SemiColorPrimaryPointerover", s[4]);
        B("SemiColorPrimaryActive", s[5]);
        B("SemiColorPrimaryDisabled", s[2]);
        B("SemiColorPrimaryLight", s[0]);
        B("SemiColorPrimaryLightPointerover", s[1]);
        B("SemiColorPrimaryLightActive", s[2]);
        B("SemiColorFocusBorder", s[3]);
        B("SemiColorLink", s[3]);
        B("SemiColorLinkPointerover", s[4]);
        B("SemiColorLinkActive", s[5]);

        return d;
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