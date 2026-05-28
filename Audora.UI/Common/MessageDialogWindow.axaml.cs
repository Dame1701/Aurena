// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Material.Icons;

namespace Audora.UI.Common;

public sealed partial class MessageDialogWindow : WindowDialog
{
    public MessageDialogWindow() : this("Title", "Message text goes here")
    {
    }

    public MessageDialogWindow(string title, string message, DialogSeverity severity = DialogSeverity.Info)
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
            DialogSeverity.Warning => (MaterialIconKind.Alert, "AudoraWarningForegroundBrush"),
            _ => (MaterialIconKind.Information, "AudoraInfoForegroundBrush")
        };

        SeverityIcon.Kind = iconKind;

        if (this.TryFindResource(resourceKey, ActualThemeVariant, out var brush))
        {
            SeverityIcon.Foreground = (IBrush)brush!;
        }
    }

    private void OkButton_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
