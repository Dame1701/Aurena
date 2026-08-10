// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.UI.Icons;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace Aurena.UI.Common;

public class SpinningIcon : ContentControl
{
    public static readonly StyledProperty<IconDescriptor> KindProperty =
        AvaloniaProperty.Register<SpinningIcon, IconDescriptor>(nameof(Kind));

    public static readonly StyledProperty<bool> IsSpinningProperty =
        AvaloniaProperty.Register<SpinningIcon, bool>(nameof(IsSpinning));

    private readonly AppIcon _icon;

    // A continuous 0→360° spin. Run against the RotateTransform on Avalonia's frame clock (RunAsync falls back
    // to Clock.GlobalClock), so it is vsync-aligned and interpolated per render frame — unlike a fixed-interval
    // UI-thread timer, which beats against the display refresh and backs up behind other UI work, both of which
    // read as a periodic stutter.
    private readonly Animation _spinAnimation;
    private readonly Border _spinBorder;
    private readonly RotateTransform _spinTransform = new(0);

    private CancellationTokenSource? _spinCts;

    public SpinningIcon()
    {
        _icon = new AppIcon();
        _spinBorder = new Border
        {
            Child = _icon,
            RenderTransformOrigin = RelativePoint.Center,
            RenderTransform = _spinTransform
        };
        Content = _spinBorder;
        Padding = new Thickness(0);
        HorizontalContentAlignment = HorizontalAlignment.Center;
        VerticalContentAlignment = VerticalAlignment.Center;

        _spinAnimation = new Animation
        {
            Duration = TimeSpan.FromSeconds(1),
            IterationCount = IterationCount.Infinite,
            Easing = new LinearEasing(),
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0d),
                    Setters =
                    {
                        new Setter(RotateTransform.AngleProperty, 0d)
                    }
                },
                new KeyFrame
                {
                    Cue = new Cue(1d),
                    Setters =
                    {
                        new Setter(RotateTransform.AngleProperty, 360d)
                    }
                }
            }
        };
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
        StopSpinning();
    }

    private void UpdateSpinning()
    {
        StopSpinning();

        if (IsSpinning)
        {
            _spinCts = new CancellationTokenSource();
            // Run on the Border (a Visual): the transform animator locates its RenderTransform (our
            // RotateTransform) and animates the angle. Loops until cancelled, ticked by the frame clock, so we
            // never touch the angle by hand.
            _ = _spinAnimation.RunAsync(_spinBorder, _spinCts.Token);
        }
    }

    private void StopSpinning()
    {
        _spinCts?.Cancel();
        _spinCts?.Dispose();
        _spinCts = null;
        _spinTransform.Angle = 0;
    }
}