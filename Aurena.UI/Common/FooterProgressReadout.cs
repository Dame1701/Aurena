// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls.Primitives;

namespace Aurena.UI.Common;

/// <summary>
///     A detail footer's live-operation readout: a message centred over a full-width progress bar, for a
///     background run the open collection cares about (today: its loudness analysis). Defined once and shared
///     by every detail view, so the two halves never drift apart in spacing or type scale.
/// </summary>
/// <remarks>
///     Stacked rather than side by side — the bar stays put as the message changes length instead of sliding
///     with it, matching the artwork readout in the Albums tab's footer. It carries no visibility logic of its
///     own: <see cref="DetailFooterBar" /> cross-fades it against the caption it replaces.
/// </remarks>
public class FooterProgressReadout : TemplatedControl
{
    public static readonly StyledProperty<string?> MessageProperty =
        AvaloniaProperty.Register<FooterProgressReadout, string?>(nameof(Message));

    /// <summary>The run's completion as a fraction (0..1), as the engine's status snapshot reports it.</summary>
    public static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<FooterProgressReadout, double>(nameof(Progress));

    public string? Message
    {
        get => GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    public double Progress
    {
        get => GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }
}