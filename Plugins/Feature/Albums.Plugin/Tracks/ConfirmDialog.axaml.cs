// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;
using Avalonia;

namespace Albums.Plugin.Tracks;

internal partial class ConfirmDialog : WindowDialog
{
    public static readonly StyledProperty<string> MessageProperty =
        AvaloniaProperty.Register<ConfirmDialog, string>(nameof(Message));

    public static readonly StyledProperty<string> ConfirmTextProperty =
        AvaloniaProperty.Register<ConfirmDialog, string>(nameof(ConfirmText), "Confirm");

    public static readonly StyledProperty<string> CancelTextProperty =
        AvaloniaProperty.Register<ConfirmDialog, string>(nameof(CancelText), "Cancel");

    public static readonly StyledProperty<bool> ShowCancelProperty =
        AvaloniaProperty.Register<ConfirmDialog, bool>(nameof(ShowCancel), true);

    private bool _confirmed;

    public ConfirmDialog()
    {
        InitializeComponent();
        DataContext = this;
        ConfirmButton.Click += (_, _) =>
        {
            _confirmed = true;
            Close();
        };
        CancelButton.Click += (_, _) => Close();
    }

    public string Message
    {
        get => GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    public string ConfirmText
    {
        get => GetValue(ConfirmTextProperty);
        set => SetValue(ConfirmTextProperty, value);
    }

    public string CancelText
    {
        get => GetValue(CancelTextProperty);
        set => SetValue(CancelTextProperty, value);
    }

    public bool ShowCancel
    {
        get => GetValue(ShowCancelProperty);
        set => SetValue(ShowCancelProperty, value);
    }

    public static Task<bool> ShowAsync(string title, string message, string confirmText = "Continue",
        string cancelText = "Cancel")
        => RunAsync(new ConfirmDialog
        {
            Title = title,
            Message = message,
            ConfirmText = confirmText,
            CancelText = cancelText
        });

    // An acknowledgement rather than a question: one "OK" button, nothing to decline.
    public static Task ShowNoticeAsync(string title, string message)
        => RunAsync(new ConfirmDialog
        {
            Title = title,
            Message = message,
            ConfirmText = "OK",
            ShowCancel = false
        });

    private static async Task<bool> RunAsync(ConfirmDialog dialog)
    {
        await dialog.ShowModalAsync();

        return dialog._confirmed;
    }
}