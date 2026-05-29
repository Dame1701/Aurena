// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI.Icons;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Audora.UI.Common;

public class LazyIcon : ContentControl
{
    public static readonly StyledProperty<bool> IsActiveProperty =
        AvaloniaProperty.Register<LazyIcon, bool>(nameof(IsActive));

    public static readonly StyledProperty<IconDescriptor> KindProperty =
        AvaloniaProperty.Register<LazyIcon, IconDescriptor>(nameof(Kind));

    public static readonly StyledProperty<double> IconSizeProperty =
        AvaloniaProperty.Register<LazyIcon, double>(nameof(IconSize), 18);

    public static readonly StyledProperty<string?> TipProperty =
        AvaloniaProperty.Register<LazyIcon, string?>(nameof(Tip));

    private AppIcon? _icon;

    public LazyIcon()
    {
        IsVisible = false;
        HorizontalContentAlignment = HorizontalAlignment.Center;
        VerticalContentAlignment = VerticalAlignment.Center;
    }

    public bool IsActive
    {
        get => GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    public IconDescriptor Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public double IconSize
    {
        get => GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
    }

    public string? Tip
    {
        get => GetValue(TipProperty);
        set => SetValue(TipProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsActiveProperty)
        {
            var active = change.GetNewValue<bool>();
            if (active)
            {
                EnsureIcon();
            }

            IsVisible = active;
        }
        else if (change.Property == TipProperty)
        {
            ToolTip.SetTip(this, Tip);
        }
    }

    private void EnsureIcon()
    {
        _icon ??= new AppIcon
        {
            Kind = Kind,
            Width = IconSize,
            Height = IconSize
        };
        Content = _icon;
    }
}
