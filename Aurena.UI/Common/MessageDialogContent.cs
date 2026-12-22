// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.UI.Common;

/// <summary>
///     The shared icon + message scaffold for the message/confirm dialogs: a large
///     severity-coloured icon beside a wrapped message, with an optional content slot
///     (<see cref="ContentControl.Content" />) below the message for extra controls
///     (e.g. a checkbox).  Centralises the layout and the severity→icon/colour mapping
///     that was previously copy-pasted into each dialog's code-behind.
/// </summary>
public class MessageDialogContent : ContentControl
{
    public static readonly StyledProperty<string> MessageProperty =
        AvaloniaProperty.Register<MessageDialogContent, string>(nameof(Message), string.Empty);

    public static readonly StyledProperty<DialogSeverity> SeverityProperty =
        AvaloniaProperty.Register<MessageDialogContent, DialogSeverity>(nameof(Severity));

    private AppIcon? _icon;

    public string Message
    {
        get => GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    public DialogSeverity Severity
    {
        get => GetValue(SeverityProperty);
        set => SetValue(SeverityProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _icon = e.NameScope.Find<AppIcon>("PART_Icon");
        ApplySeverity();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SeverityProperty)
        {
            ApplySeverity();
        }
    }

    private void ApplySeverity()
    {
        if (_icon is null)
        {
            return;
        }

        var (iconKind, resourceKey) = Severity switch
        {
            DialogSeverity.Error => (PackIconPhosphorIconsKind.WarningCircle, "AurenaErrorForegroundBrush"),
            DialogSeverity.Warning => (PackIconPhosphorIconsKind.Warning, "AurenaWarningForegroundBrush"),
            DialogSeverity.Success => (PackIconPhosphorIconsKind.CheckCircle, "AurenaSuccessForegroundBrush"),
            _ => (PackIconPhosphorIconsKind.Info, "AurenaInfoForegroundBrush")
        };

        _icon.Kind = iconKind;

        if (this.TryFindResource(resourceKey, ActualThemeVariant, out var brush))
        {
            _icon.Foreground = (IBrush)brush!;
        }
    }
}