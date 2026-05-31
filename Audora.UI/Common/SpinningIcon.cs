// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Linq;
using Audora.UI.Icons;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ReactiveUI.Avalonia;

namespace Audora.UI.Common;

public class SpinningIcon : ContentControl
{
    public static readonly StyledProperty<IconDescriptor> KindProperty =
        AvaloniaProperty.Register<SpinningIcon, IconDescriptor>(nameof(Kind));

    public static readonly StyledProperty<bool> IsSpinningProperty =
        AvaloniaProperty.Register<SpinningIcon, bool>(nameof(IsSpinning));

    private readonly AppIcon _icon;
    private readonly RotateTransform _spinTransform = new(0);
    private IDisposable? _spinSubscription;

    public SpinningIcon()
    {
        _icon = new AppIcon();
        var border = new Border
        {
            Child = _icon,
            RenderTransformOrigin = RelativePoint.Center,
            RenderTransform = _spinTransform
        };
        Content = border;
        Padding = new Thickness(0);
        HorizontalContentAlignment = HorizontalAlignment.Center;
        VerticalContentAlignment = VerticalAlignment.Center;
    }

    public IconDescriptor Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public bool IsSpinning
    {
        get => GetValue(IsSpinningProperty);
        set => SetValue(IsSpinningProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == KindProperty)
        {
            _icon.Kind = Kind;
        }
        else if (change.Property == WidthProperty)
        {
            _icon.Width = Width;
        }
        else if (change.Property == HeightProperty)
        {
            _icon.Height = Height;
        }
        else if (change.Property == IsSpinningProperty)
        {
            UpdateSpinning();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        UpdateSpinning();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _spinSubscription?.Dispose();
        _spinSubscription = null;
    }

    private void UpdateSpinning()
    {
        _spinSubscription?.Dispose();
        _spinSubscription = null;

        if (IsSpinning)
        {
            _spinSubscription = Observable
                .Interval(TimeSpan.FromMilliseconds(16))
                .ObserveOn(AvaloniaScheduler.Instance)
                .Subscribe(_ => _spinTransform.Angle = (_spinTransform.Angle + 6.0) % 360.0);
        }
        else
        {
            _spinTransform.Angle = 0;
        }
    }
}