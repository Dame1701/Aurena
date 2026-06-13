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
    public static readonly StyledProperty<IconDescriptor> KindProperty =
        AvaloniaProperty.Register<AppIcon, IconDescriptor>(nameof(Kind));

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

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == KindProperty)
        {
            UpdateContent(change.GetNewValue<IconDescriptor>());
        }
        else if ((change.Property == WidthProperty || change.Property == HeightProperty) && Content is MaterialIcon mi)
        {
            ApplySizeToIcon(mi);
        }
    }

    private void UpdateContent(IconDescriptor descriptor)
    {
        if (descriptor.Geometry is { } geo)
        {
            var path = new AvaloniaPath
            {
                Data = geo,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            path.Bind(Shape.FillProperty, this.GetObservable(ForegroundProperty));
            Content = path;
        }
        else
        {
            var mi = new MaterialIcon { Kind = descriptor.MaterialIconKind ?? default };
            ApplySizeToIcon(mi);
            Content = mi;
        }
    }

    private void ApplySizeToIcon(MaterialIcon mi)
    {
        if (!double.IsNaN(Width))
        {
            mi.Width = Width;
        }

        if (!double.IsNaN(Height))
        {
            mi.Height = Height;
        }
    }
}