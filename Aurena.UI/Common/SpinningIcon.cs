// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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

    // Style class toggled on the Border to start/stop the spin (see the style built in the ctor).
    private const string SpinClass = "spin";
    public static readonly StyledProperty<IconDescriptor> KindProperty =
        AvaloniaProperty.Register<SpinningIcon, IconDescriptor>(nameof(Kind));

    public static readonly StyledProperty<bool> IsSpinningProperty =
        AvaloniaProperty.Register<SpinningIcon, bool>(nameof(IsSpinning));

    private readonly AppIcon _icon;

    // A continuous 0→360° spin, run on Avalonia's frame clock so it is vsync-aligned and interpolated per render
    // frame — unlike a fixed-interval UI-thread timer, which beats against the display refresh and backs up behind
    // other UI work, both of which read as a periodic stutter. An infinite animation must be attached through a
    // Style (RunAsync rejects looping animations); we add it to the Border's own styles and gate it with the
    // SpinClass style class. When the class is removed the animator deactivates and Angle reverts to its base (0).
    private readonly Border _spinBorder;
    private readonly RotateTransform _spinTransform = new(0);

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

        var spinAnimation = new Animation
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

        _spinBorder.Styles.Add(new Style(x => x.OfType<Border>().Class(SpinClass))
        {
            Animations =
            {
                spinAnimation
            }
        });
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

    private void UpdateSpinning()
    {
        _spinBorder.Classes.Remove(SpinClass);
        if (IsSpinning)
        {
            _spinBorder.Classes.Add(SpinClass);
        }
    }
}