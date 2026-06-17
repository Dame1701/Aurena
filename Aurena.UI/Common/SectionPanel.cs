// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;

namespace Aurena.UI.Common;

/// <summary>
///     A titled card used throughout editor views to group related settings.
///     Renders a small section label above a rounded, background-filled border
///     that contains arbitrary <see cref="ContentControl.Content" />.
/// </summary>
/// <remarks>
///     The internal layout uses <c>Grid RowDefinitions="Auto,*"</c> so the content
///     border stretches to fill available height when placed in a <c>*</c> Grid row,
///     and auto-sizes when placed in a <c>StackPanel</c> or <c>Auto</c> row.
///     <para>
///         Set <see cref="ContentHeight" /> to a fixed pixel value only when the
///         content area needs a specific height (e.g. the Spectrum VU meter).
///         Leave it as <see cref="double.NaN" /> (the default) for auto-sizing.
///     </para>
///     <para>
///         The panel is collapsed by default. Set <see cref="IsExpanded" /> to
///         <c>true</c> (or bind it two-way) to expand it programmatically or to
///         persist state across sessions.
///     </para>
/// </remarks>
public class SectionPanel : ContentControl
{
    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<SectionPanel, string>(nameof(Title), string.Empty);

    /// <summary>
    ///     Optional fixed height for the content border.  Defaults to
    ///     <see cref="double.NaN" /> which lets the border auto-size to its content.
    /// </summary>
    public static readonly StyledProperty<double> ContentHeightProperty =
        AvaloniaProperty.Register<SectionPanel, double>(nameof(ContentHeight), double.NaN);

    /// <summary>
    ///     Whether the content area is currently expanded.  Defaults to <c>false</c>.
    ///     Bind two-way to persist expanded state in a view-model.
    /// </summary>
    public static readonly StyledProperty<bool> IsExpandedProperty =
        AvaloniaProperty.Register<SectionPanel, bool>(nameof(IsExpanded));

    /// <summary>
    ///     Whether the expand/collapse toggle icon is shown.  Defaults to <c>true</c>.
    ///     Set to <c>false</c> to hide the chevron and keep the panel permanently expanded.
    /// </summary>
    public static readonly StyledProperty<bool> IsExpandableProperty =
        AvaloniaProperty.Register<SectionPanel, bool>(nameof(IsExpandable), true);

    /// <summary>
    ///     Optional toolbar shown beneath the content, separated by a divider line — the
    ///     list/control-over-buttons look used by the editor list panels.  When <c>null</c>
    ///     no divider is drawn and the panel is just its content.
    /// </summary>
    public static readonly StyledProperty<object?> FooterProperty =
        AvaloniaProperty.Register<SectionPanel, object?>(nameof(Footer));

    private static readonly SineEaseInOut Easing = new();

    private Border? _contentBorder;

    public string Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public double ContentHeight
    {
        get => GetValue(ContentHeightProperty);
        set => SetValue(ContentHeightProperty, value);
    }

    public bool IsExpanded
    {
        get => GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    public bool IsExpandable
    {
        get => GetValue(IsExpandableProperty);
        set => SetValue(IsExpandableProperty, value);
    }

    public object? Footer
    {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        _contentBorder = e.NameScope.Find<Border>("PART_ContentBorder");

        var btn = e.NameScope.Find<Button>("PART_ToggleButton");
        if (btn is not null)
        {
            btn.Click += (_, _) => IsExpanded = !IsExpanded;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsExpandedProperty && _contentBorder is not null && IsExpandable)
        {
            AnimateContent((bool)change.NewValue!);
        }
    }

    private void AnimateContent(bool expand)
    {
        _contentBorder!.Transitions = null;

        // When collapsed MaxHeight=0 clamps DesiredSize to 0, so lift it before measuring.
        // No render happens until we return to the Dispatcher, so this is invisible.
        _contentBorder.MaxHeight = double.PositiveInfinity;
        _contentBorder.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var targetHeight = _contentBorder.DesiredSize.Height;
        if (targetHeight <= 0 || double.IsInfinity(targetHeight) || double.IsNaN(targetHeight))
        {
            targetHeight = 400;
        }

        // Scale duration proportionally so short panels don't race through the easing curve.
        var duration = TimeSpan.FromMilliseconds(Math.Clamp(targetHeight * 0.9, 200, 450));

        var transition = new DoubleTransition
        {
            Property = MaxHeightProperty,
            Duration = duration,
            Easing = Easing
        };

        if (expand)
        {
            _contentBorder.MaxHeight = 0;
            _contentBorder.Transitions = [transition];
            _contentBorder.MaxHeight = targetHeight;
            // Release the cap once the slide finishes so content can grow freely.
            var timer = new Timer(_ =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _contentBorder.Transitions = null;
                    _contentBorder.MaxHeight = double.PositiveInfinity;
                });
            }, null, duration + TimeSpan.FromMilliseconds(20), Timeout.InfiniteTimeSpan);
            _ = timer;
        }
        else
        {
            // Snap the cap to the current rendered height before collapsing so the
            // transition starts from where the content actually is.
            _contentBorder.MaxHeight = _contentBorder.Bounds.Height > 0
                ? _contentBorder.Bounds.Height
                : targetHeight;
            _contentBorder.Transitions = [transition];
            _contentBorder.MaxHeight = 0;
        }
    }
}