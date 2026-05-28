// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Material.Icons;

namespace Audora.UI.Common;

public sealed partial class ConfirmMessageDialogWindow : WindowDialog
{
    public ConfirmMessageDialogWindow() : this("Title", "Message text goes here")
    {
    }

    public ConfirmMessageDialogWindow(string title, string message, DialogSeverity severity = DialogSeverity.Warning)
    {
        InitializeComponent();
        Title = title;
        MessageText.Text = message;
        ApplySeverity(severity);
    }

    private void ApplySeverity(DialogSeverity severity)
    {
        var (iconKind, resourceKey) = severity switch
        {
            DialogSeverity.Error => (MaterialIconKind.AlertCircle, "AudoraErrorForegroundBrush"),
            DialogSeverity.Info => (MaterialIconKind.Information, "AudoraInfoForegroundBrush"),
            _ => (MaterialIconKind.Alert, "AudoraWarningForegroundBrush")
        };

        SeverityIcon.Kind = iconKind;

        if (this.TryFindResource(resourceKey, ActualThemeVariant, out var brush))
        {
            SeverityIcon.Foreground = (IBrush)brush!;
        }
    }

    private void YesButton_Click(object? sender, RoutedEventArgs e)
    {
        Close(true);
    }

    private void NoButton_Click(object? sender, RoutedEventArgs e)
    {
        Close(false);
    }
}
