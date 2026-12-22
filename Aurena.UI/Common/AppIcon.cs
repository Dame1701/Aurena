// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Icons;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Material.Icons.Avalonia;
using AvaloniaPath = Avalonia.Controls.Shapes.Path;

namespace Aurena.UI.Common;

public class AppIcon : ContentControl
{
    // Last-resort footprint used only until the per-Size style in Themes/Controls/AppIcon.axaml supplies Width/Height.
    private const double DefaultPixels = 20;

    public static readonly StyledProperty<IconDescriptor> KindProperty =
        AvaloniaProperty.Register<AppIcon, IconDescriptor>(nameof(Kind));

    // Named size; the per-Size styles in Themes/Controls/AppIcon.axaml map it to Width/Height + a default Weight.
    // Explicit Width/Height/Weight on an instance override those.
    public static readonly StyledProperty<IconSize> SizeProperty =
        AvaloniaProperty.Register<AppIcon, IconSize>(nameof(Size), IconSize.Medium);

    // Per-instance Phosphor weight override; Inherit (default) = use the weight the Size defines.
    public static readonly StyledProperty<PhosphorWeight> WeightProperty =
        AvaloniaProperty.Register<AppIcon, PhosphorWeight>(nameof(Weight));

    // When true, a Phosphor glyph is scaled by its 256x256 design canvas rather than its tight ink
    // bounds, so swapping between glyphs of differing ink width (e.g. the volume button's
    // SpeakerNone/Low/High) keeps the shared shape a constant size instead of jumping. No effect on
    // Material/Geometry kinds, which carry no such canvas.
    public static readonly StyledProperty<bool> NormaliseScaleProperty =
        AvaloniaProperty.Register<AppIcon, bool>(nameof(NormaliseScale));

    public AppIcon()
    {
        Padding = new Thickness(0);
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
    }

    public IconDescriptor Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public IconSize Size
    {
        get => GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    public PhosphorWeight Weight
    {
        get => GetValue(WeightProperty);
        set => SetValue(WeightProperty, value);
    }

    public bool NormaliseScale
    {
        get => GetValue(NormaliseScaleProperty);
        set => SetValue(NormaliseScaleProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != KindProperty
            && change.Property != WeightProperty
            && change.Property != NormaliseScaleProperty
            && change.Property != WidthProperty
            && change.Property != HeightProperty)
        {
            return;
        }

        // Not while off the tree, and the reason is the window closing rather than anything ordinary.
        // Detaching a logical tree invalidates each element's styles on the way out, which unsets the
        // Width/Height this control takes from the per-Size style — arriving here as a property change like
        // any other, so a whole icon gets rebuilt (geometry, Path, a fresh Foreground binding) for a control
        // that is being destroyed, once for every AppIcon on screen. Measured, that was ~6% of the time the
        // UI thread spends frozen on a quit, spent entirely on work nothing will ever draw.
        //
        // Reads as the cause rather than a special case because Avalonia clears the logical root *before*
        // it invalidates the styles, so by the time those unsets land this control already knows it is off
        // the tree. Icons set up before the tree is attached are covered by the rebuild in
        // OnAttachedToLogicalTree below.
        if (!((ILogical)this).IsAttachedToLogicalTree)
        {
            return;
        }

        RebuildContent();
    }

    // The build every instance is guaranteed: properties set in XAML land before the control is attached,
    // and the guard above skips those. Once (re)attached the icon is built from whatever it now holds.
    protected override void OnAttachedToLogicalTree(LogicalTreeAttachmentEventArgs e)
    {
        base.OnAttachedToLogicalTree(e);
        RebuildContent();
    }

    private void RebuildContent()
    {
        // Width/Height are normally supplied by the per-Size style in Themes/Controls/AppIcon.axaml (or an explicit
        // local override); DefaultPixels only covers the transient gap before that style applies.
        var width = double.IsNaN(Width) ? DefaultPixels : Width;
        var height = double.IsNaN(Height) ? width : Height;
        var descriptor = Kind;

        if (ResolveGeometry(descriptor) is { } geo)
        {
            if (NormaliseScale && descriptor.PhosphorKind is not null)
            {
                Content = BuildCanvasScaledContent(geo, width, height);
            }
            else
            {
                var path = new AvaloniaPath
                {
                    Data = geo,
                    Width = width,
                    Height = height,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                path.Bind(Shape.FillProperty, this.GetObservable(ForegroundProperty));
                Content = path;
            }
        }
        else
        {
            Content = new MaterialIcon
            {
                Kind = descriptor.MaterialIconKind ?? default,
                Width = width,
                Height = height
            };
        }
    }

    // Draws the glyph at its native coordinates inside the fixed 256x256 design canvas, then scales
    // that whole canvas (layout-affecting) down to the requested width/height. Because the scale is
    // tied to the canvas rather than each glyph's ink bounds, glyphs that share a shape but differ in
    // ink width render at a constant size — the volume button's speaker cone stays put while only the
    // sound waves grow.
    private Control BuildCanvasScaledContent(Geometry geo, double width, double height)
    {
        var path = new AvaloniaPath
        {
            Data = geo,
            Stretch = Stretch.None
        };
        path.Bind(Shape.FillProperty, this.GetObservable(ForegroundProperty));

        var canvas = new Canvas
        {
            Width = PhosphorIcons.DesignCanvas,
            Height = PhosphorIcons.DesignCanvas
        };
        canvas.Children.Add(path);

        return new LayoutTransformControl
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            LayoutTransform = new ScaleTransform(
                width / PhosphorIcons.DesignCanvas,
                height / PhosphorIcons.DesignCanvas),
            Child = canvas
        };
    }

    // Phosphor glyphs are weighted here (deferred from XAML) using the resolved size/weight; plain
    // Geometry icons pass through. Returns null for Material kinds (rendered as MaterialIcon).
    private Geometry? ResolveGeometry(IconDescriptor descriptor)
    {
        if (descriptor.PhosphorKind is { } phosphor)
        {
            return PhosphorIcons.Geometry(PhosphorIcons.WithWeight(phosphor, Weight));
        }

        return descriptor.Geometry;
    }
}