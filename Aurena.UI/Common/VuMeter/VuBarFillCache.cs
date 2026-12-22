// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace Aurena.UI.Common;

/// <summary>
///     Caches the accent-derived gradient the VU bars are filled with, rebuilding it only when what it is
///     derived from actually changes.
/// </summary>
internal sealed class VuBarFillCache
{
    private Color _accent;
    private ThemeVariant? _variant;
    private bool _built;

    /// <summary>The cached gradient. Null until the first <see cref="Refresh" />.</summary>
    public IBrush? Fill { get; private set; }

    /// <summary>
    ///     Rebuilds <see cref="Fill" /> if it is stale. Returns whether it was rebuilt.
    ///     <para>
    ///         The accent is part of the key, not just the variant: an accent is applied by recolouring the
    ///         registered brush in place (so DynamicResource consumers repaint without a restart), which
    ///         changes neither the resource's identity nor the theme variant. Since the gradient copies the
    ///         colour out into an immutable brush rather than holding the live one — as the track and peak
    ///         brushes do — keying on the variant alone left the bars frozen at whatever accent happened to
    ///         be live when the owning control first rendered.
    ///     </para>
    /// </summary>
    public bool Refresh(ThemeVariant? variant, Color accent)
    {
        if (_built && _accent == accent && Equals(_variant, variant))
        {
            return false;
        }

        _accent = accent;
        _variant = variant;
        _built = true;
        Fill = BuildFill(accent);
        return true;
    }

    // Vertical accent gradient per bar: hot at the top of the fill, fading to a dimmer base.
    // RelativeToBoundingBox maps the gradient onto each drawn rectangle, so every bar reads
    // top-bright→bottom-dim regardless of its height — one brush instance serves every bar.
    private static IBrush BuildFill(Color accent) =>
        new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Lighten(accent, 0.28), 0.0),
                new GradientStop(accent, 0.55),
                new GradientStop(Darken(accent, 0.38), 1.0)
            }
        }.ToImmutable();

    /// <summary>Blends <paramref name="c" /> toward white by <paramref name="amount" /> (0–1).</summary>
    private static Color Lighten(Color c, double amount) =>
        Color.FromArgb(
            c.A,
            (byte)Math.Clamp(c.R + (255 - c.R) * amount, 0, 255),
            (byte)Math.Clamp(c.G + (255 - c.G) * amount, 0, 255),
            (byte)Math.Clamp(c.B + (255 - c.B) * amount, 0, 255));

    /// <summary>Blends <paramref name="c" /> toward black by <paramref name="amount" /> (0–1).</summary>
    private static Color Darken(Color c, double amount) =>
        Color.FromArgb(
            c.A,
            (byte)Math.Clamp(c.R * (1 - amount), 0, 255),
            (byte)Math.Clamp(c.G * (1 - amount), 0, 255),
            (byte)Math.Clamp(c.B * (1 - amount), 0, 255));
}
