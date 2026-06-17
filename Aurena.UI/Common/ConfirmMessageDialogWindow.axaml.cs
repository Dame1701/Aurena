// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.UI.Common;

internal sealed partial class ConfirmMessageDialogWindow : WindowDialog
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
            DialogSeverity.Error => (PackIconPhosphorIconsKind.WarningCircle, "AurenaErrorForegroundBrush"),
            DialogSeverity.Info => (PackIconPhosphorIconsKind.Info, "AurenaInfoForegroundBrush"),
            _ => (PackIconPhosphorIconsKind.Warning, "AurenaWarningForegroundBrush")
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