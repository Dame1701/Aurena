// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI.Icons;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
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

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == KindProperty
            || change.Property == WeightProperty
            || change.Property == WidthProperty
            || change.Property == HeightProperty)
        {
            RebuildContent();
        }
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
