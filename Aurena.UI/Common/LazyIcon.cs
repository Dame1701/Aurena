// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Icons;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Aurena.UI.Common;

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

        // The glyph is a Path whose only hit-testable region is its ink (thin strokes), so a tooltip attached
        // here would fire only when the pointer is exactly over a stroke — reading as "no tooltip". A transparent
        // background makes the whole icon footprint hit-testable so hovering anywhere over it shows the tip.
        Background = Brushes.Transparent;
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

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // Apply the current IsActive on attach (including container reuse), so a badge that is already
        // active on first render shows without waiting for a transition — OnPropertyChanged only fires
        // on a *change*, which never happens when the bound value is true from the moment the row is built.
        ApplyActiveState();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsActiveProperty)
        {
            ApplyActiveState();
        }
        else if (change.Property == TipProperty)
        {
            ToolTip.SetTip(this, Tip);
        }
    }

    private void ApplyActiveState()
    {
        if (IsActive)
        {
            EnsureIcon();
        }

        IsVisible = IsActive;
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