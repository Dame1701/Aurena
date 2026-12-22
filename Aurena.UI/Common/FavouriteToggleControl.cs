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

// A single heart that toggles a track's "favourite" ("love") state. Clicking flips it; hovering previews
// the filled heart. The read-only mode paints the state without responding to input (a playlist row shows
// the favourite carried through from the source track, but doesn't let you edit it there). Drawn directly
// (no child controls), mirroring StarRatingControl, so it stays cheap inside virtualized track rows.
public class FavouriteToggleControl : Control
{
    // Phosphor icons are authored on a 256x256 canvas.
    private const double IconCanvas = 256;

    public static readonly StyledProperty<bool> IsFavouriteProperty =
        AvaloniaProperty.Register<FavouriteToggleControl, bool>(
            nameof(IsFavourite), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<double> IconSizeProperty =
        AvaloniaProperty.Register<FavouriteToggleControl, double>(nameof(IconSize), 14);

    public static readonly StyledProperty<bool> IsReadOnlyProperty =
        AvaloniaProperty.Register<FavouriteToggleControl, bool>(nameof(IsReadOnly));

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        AvaloniaProperty.Register<FavouriteToggleControl, IBrush?>(
            nameof(Foreground), new SolidColorBrush(Color.FromRgb(0xE0, 0x24, 0x5E)), true);

    public static readonly StyledProperty<IBrush?> UnfavouritedBrushProperty =
        AvaloniaProperty.Register<FavouriteToggleControl, IBrush?>(
            nameof(UnfavouritedBrush), new SolidColorBrush(Color.FromArgb(80, 128, 128, 128)));

    private static readonly Geometry HeartGeometry =
        PhosphorIcons.Geometry(PackIconPhosphorIconsKind.HeartFill);

    private static readonly Geometry HeartOutlineGeometry =
        PhosphorIcons.Geometry(PackIconPhosphorIconsKind.Heart);

    static FavouriteToggleControl()
    {
        AffectsRender<FavouriteToggleControl>(
            IsFavouriteProperty, IconSizeProperty, ForegroundProperty, UnfavouritedBrushProperty);
        AffectsMeasure<FavouriteToggleControl>(IconSizeProperty);
    }

    public bool IsFavourite
    {
        get => GetValue(IsFavouriteProperty);
        set => SetValue(IsFavouriteProperty, value);
    }

    public double IconSize
    {
        get => GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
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

    public IBrush? UnfavouritedBrush
    {
        get => GetValue(UnfavouritedBrushProperty);
        set => SetValue(UnfavouritedBrushProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
        => new(IconSize, IconSize);

    public override void Render(DrawingContext context)
    {
        // A transparent fill across the whole control makes the full row-height cell clickable, not just
        // the painted glyph.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));

        // A plain binary toggle: filled heart when the track is a favourite, outline when not. No hover
        // preview — unlike a graded star rating, there's nothing to preview, so hover leaves it unchanged.
        var geometry = IsFavourite ? HeartGeometry : HeartOutlineGeometry;
        var brush = IsFavourite ? Foreground : UnfavouritedBrush;
        if (brush is null)
        {
            return;
        }

        var scale = IconSize / IconCanvas;
        var yOffset = Math.Max(0, (Bounds.Height - IconSize) / 2);
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(0, yOffset)))
        {
            context.DrawGeometry(brush, null, geometry);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (IsReadOnly || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        IsFavourite = !IsFavourite;
        e.Handled = true;
    }
}