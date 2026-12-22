// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Icons;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.UI.Common;

// A horizontal row of five stars. Clicking star N sets the rating to N; clicking the
// star that equals the current rating clears it to 0. Hovering previews the fill.
// Drawn directly (no child controls) so it stays cheap inside virtualized track rows.
public class StarRatingControl : Control
{
    public const int MaxRating = 5;

    // Material icons are authored on a 24x24 canvas.
    private const double IconCanvas = 256;

    public static readonly StyledProperty<int> RatingProperty =
        AvaloniaProperty.Register<StarRatingControl, int>(
            nameof(Rating), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<double> IconSizeProperty =
        AvaloniaProperty.Register<StarRatingControl, double>(nameof(IconSize), 14);

    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<StarRatingControl, double>(nameof(Spacing), 2);

    public static readonly StyledProperty<bool> IsReadOnlyProperty =
        AvaloniaProperty.Register<StarRatingControl, bool>(nameof(IsReadOnly));

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        AvaloniaProperty.Register<StarRatingControl, IBrush?>(
            nameof(Foreground), new SolidColorBrush(Color.FromRgb(0xF5, 0xA6, 0x23)), true);

    public static readonly StyledProperty<IBrush?> UnratedBrushProperty =
        AvaloniaProperty.Register<StarRatingControl, IBrush?>(
            nameof(UnratedBrush), new SolidColorBrush(Color.FromArgb(80, 128, 128, 128)));

    private static readonly Geometry StarGeometry =
        PhosphorIcons.Geometry(PackIconPhosphorIconsKind.StarFill);

    private static readonly Geometry StarOutlineGeometry =
        PhosphorIcons.Geometry(PackIconPhosphorIconsKind.Star);

    private int _hoverRating;

    static StarRatingControl()
    {
        AffectsRender<StarRatingControl>(RatingProperty, IconSizeProperty, SpacingProperty, ForegroundProperty,
            UnratedBrushProperty);
        AffectsMeasure<StarRatingControl>(IconSizeProperty, SpacingProperty);
    }

    public int Rating
    {
        get => GetValue(RatingProperty);
        set => SetValue(RatingProperty, value);
    }

    public double IconSize
    {
        get => GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
    }

    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    public bool IsReadOnly
    {
        get => GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public IBrush? UnratedBrush
    {
        get => GetValue(UnratedBrushProperty);
        set => SetValue(UnratedBrushProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = MaxRating * IconSize + (MaxRating - 1) * Spacing;
        return new Size(width, IconSize);
    }

    public override void Render(DrawingContext context)
    {
        // A transparent fill across the whole control makes the gaps between stars and the
        // full row height clickable, not just the painted glyphs.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));

        var effective = _hoverRating > 0 ? _hoverRating : Math.Clamp(Rating, 0, MaxRating);
        var scale = IconSize / IconCanvas;
        var yOffset = Math.Max(0, (Bounds.Height - IconSize) / 2);

        for (var i = 0; i < MaxRating; i++)
        {
            var lit = i < effective;
            var geometry = lit ? StarGeometry : StarOutlineGeometry;
            var brush = lit ? Foreground : UnratedBrush;
            if (brush is null)
            {
                continue;
            }

            var x = i * (IconSize + Spacing);
            using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, yOffset)))
            {
                context.DrawGeometry(brush, null, geometry);
            }
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (IsReadOnly)
        {
            return;
        }

        var hovered = StarAt(e.GetPosition(this).X);
        if (hovered != _hoverRating)
        {
            _hoverRating = hovered;
            InvalidateVisual();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hoverRating != 0)
        {
            _hoverRating = 0;
            InvalidateVisual();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (IsReadOnly || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var star = StarAt(e.GetPosition(this).X);
        if (star > 0)
        {
            Rating = Rating == star ? 0 : star;
            e.Handled = true;
        }
    }

    private int StarAt(double x)
    {
        var step = IconSize + Spacing;
        if (step <= 0)
        {
            return 0;
        }

        var index = (int)(x / step);
        return Math.Clamp(index + 1, 0, MaxRating);
    }
}