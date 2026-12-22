// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Icons;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace Aurena.Hosts.Workflows;

/// <summary>
///     One node in the Workflows tab's left-to-right diagram: an icon, its title, and a fill that grows across
///     the card as the node progresses (green while running and when done, red when it failed). Lives in the
///     host next to its only consumer rather than in <c>Aurena.UI</c> — nothing outside the host draws a
///     workflow node, and hoisting it would drag <see cref="WorkflowNodeDisplayStatus" /> public with it.
///     <para>
///         The template lives in <c>WorkflowsHubView.axaml</c>'s styles, following the house
///         TemplatedControl-plus-style pattern (see <c>Themes/Controls/Badge.axaml</c>), with the state colours
///         driven off <see cref="Status" /> selectors so the card owns its own appearance.
///     </para>
/// </summary>
internal sealed class WorkflowNodeCard : TemplatedControl
{
    /// <summary>
    ///     The narrowest a card body is allowed to get. Cards stretch to fill the row equally (the gutters stay
    ///     constant), but never shrink below this — a chain too long to fit overflows and the row scrolls
    ///     instead. <see cref="WorkflowNodeChainPanel" /> lays the chain out against it.
    ///     <para>
    ///         <c>public</c> only because <c>x:Static</c> cannot resolve an internal member; the class itself is
    ///         internal, so nothing escapes the assembly.
    ///     </para>
    /// </summary>
    public const double MinBodyWidth = 132d;

    /// <summary>
    ///     The fixed width of the gutter after each card that holds its hand-off cluster (OUTPUT → INPUT). Held
    ///     constant so the cards — not the gaps — absorb the row's slack. The template sizes the cluster column
    ///     to it via <c>x:Static</c> and <see cref="WorkflowNodeChainPanel" /> reserves it between cards.
    /// </summary>
    public const double GutterWidth = 150d;

    public static readonly StyledProperty<IconDescriptor> IconProperty =
        AvaloniaProperty.Register<WorkflowNodeCard, IconDescriptor>(nameof(Icon));

    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<WorkflowNodeCard, string>(nameof(Title), string.Empty);

    /// <summary>The node's one-line explanation. Shown on hover only — at four-plus nodes a row it would dominate.</summary>
    public static readonly StyledProperty<string> DescriptionProperty =
        AvaloniaProperty.Register<WorkflowNodeCard, string>(nameof(Description), string.Empty);

    public static readonly StyledProperty<WorkflowNodeDisplayStatus> StatusProperty =
        AvaloniaProperty.Register<WorkflowNodeCard, WorkflowNodeDisplayStatus>(nameof(Status));

    /// <summary>Live completion, 0..100. Drives the width of the card's progress fill.</summary>
    public static readonly StyledProperty<double> PercentProperty =
        AvaloniaProperty.Register<WorkflowNodeCard, double>(nameof(Percent));

    /// <summary>The status line under the title ("File 7 of 40"), or the node's terminal state.</summary>
    public static readonly StyledProperty<string> StatusTextProperty =
        AvaloniaProperty.Register<WorkflowNodeCard, string>(nameof(StatusText), string.Empty);

    /// <summary>
    ///     Whether the node has a successor — draws the hand-off cluster (OUTPUT → INPUT) in the gutter to
    ///     the next card. False on the last node, which has nothing to hand on to. A node's inbound port is
    ///     drawn by its predecessor's cluster, so there is no separate <c>HasInput</c>.
    /// </summary>
    public static readonly StyledProperty<bool> HasOutputProperty =
        AvaloniaProperty.Register<WorkflowNodeCard, bool>(nameof(HasOutput));

    /// <summary>
    ///     Whether this node's successor has begun — lights the INPUT port in the hand-off cluster. The cluster
    ///     draws the <i>next</i> node's inbound port, so that port's lit state is the successor's to declare, not
    ///     this card's own status. Stays lit once set, so a completed workflow shows every hand-off connected.
    /// </summary>
    public static readonly StyledProperty<bool> SuccessorStartedProperty =
        AvaloniaProperty.Register<WorkflowNodeCard, bool>(nameof(SuccessorStarted));

    // Progress is drawn as a horizontal ScaleX on the fill layer rather than a width: a star-column or width
    // binding re-runs layout on every progress tick, where a render transform is composited only. Applied from
    // here rather than bound in the template because a Transform is not a visual, so neither TemplateBinding
    // nor a compiled binding reaches it from inside the ControlTemplate.
    private readonly ScaleTransform _fill = new(0d, 1d);

    public IconDescriptor Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public string Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Description
    {
        get => GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public WorkflowNodeDisplayStatus Status
    {
        get => GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    public double Percent
    {
        get => GetValue(PercentProperty);
        set => SetValue(PercentProperty, value);
    }

    public string StatusText
    {
        get => GetValue(StatusTextProperty);
        set => SetValue(StatusTextProperty, value);
    }

    public bool HasOutput
    {
        get => GetValue(HasOutputProperty);
        set => SetValue(HasOutputProperty, value);
    }

    public bool SuccessorStarted
    {
        get => GetValue(SuccessorStartedProperty);
        set => SetValue(SuccessorStartedProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        e.NameScope.Find<Border>("PART_Fill")!.RenderTransform = _fill;
        ApplyFill();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == PercentProperty)
        {
            ApplyFill();
        }
    }

    private void ApplyFill() => _fill.ScaleX = Math.Clamp(Percent / 100d, 0d, 1d);
}