// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;

namespace Aurena.UI.Common;

/// <summary>
///     The shared footer for a networked settings section (AudioMuse, Assistant, Remote Web, Subsonic): a
///     consistent helper line and Save button, a progress bar while a check runs, and the pass/fail check
///     list below. Every networked section drops this in so they all read and behave identically.
/// </summary>
/// <remarks>
///     A section that needs extra buttons beside Save (e.g. Remote Web's generate-certificate and QR
///     buttons) supplies them as the control's <see cref="ContentControl.Content" />; they render to the
///     left of Save. Pair with <see cref="Editors.NetworkedSettingsSectionViewModel" />, binding
///     <see cref="SaveCommand" />, <see cref="IsVerifying" /> and <see cref="Checks" /> to the base's members.
/// </remarks>
public class ConnectionChecksPanel : ContentControl
{
    public static readonly StyledProperty<ICommand?> SaveCommandProperty =
        AvaloniaProperty.Register<ConnectionChecksPanel, ICommand?>(nameof(SaveCommand));

    public static readonly StyledProperty<bool> IsVerifyingProperty =
        AvaloniaProperty.Register<ConnectionChecksPanel, bool>(nameof(IsVerifying));

    public static readonly StyledProperty<IEnumerable?> ChecksProperty =
        AvaloniaProperty.Register<ConnectionChecksPanel, IEnumerable?>(nameof(Checks));

    /// <summary>Persist-and-verify command — wired to the base view-model's <c>SaveCommand</c>.</summary>
    public ICommand? SaveCommand
    {
        get => GetValue(SaveCommandProperty);
        set => SetValue(SaveCommandProperty, value);
    }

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