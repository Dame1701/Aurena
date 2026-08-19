// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Aurena.UI.Common;

/// <summary>
///     The pass/fail connection-check list on its own: an indeterminate progress bar while a check runs, then
///     the aligned check rows (icon, label, accent detail). Shared so it can appear both inside
///     <see cref="ConnectionChecksPanel" /> (below the Save button) and standalone where there is no Save —
///     e.g. the Last.fm sub-panel, whose action is an OAuth connect rather than a save.
/// </summary>
public class ConnectionChecksList : TemplatedControl
{
    public static readonly StyledProperty<bool> IsVerifyingProperty =
        AvaloniaProperty.Register<ConnectionChecksList, bool>(nameof(IsVerifying));

    public static readonly StyledProperty<IEnumerable?> ChecksProperty =
        AvaloniaProperty.Register<ConnectionChecksList, IEnumerable?>(nameof(Checks));

    /// <summary>Shows the indeterminate progress bar while a check run is in flight.</summary>
    public bool IsVerifying
    {
        get => GetValue(IsVerifyingProperty);
        set => SetValue(IsVerifyingProperty, value);
    }

    /// <summary>The <see cref="Editors.VerificationCheck" /> results to list.</summary>
    public IEnumerable? Checks
    {
        get => GetValue(ChecksProperty);
        set => SetValue(ChecksProperty, value);
    }
}
