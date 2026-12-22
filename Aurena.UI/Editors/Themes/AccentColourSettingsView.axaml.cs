// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using Aurena.UI.Common;
using Aurena.UI.Reactive;
using Avalonia.Interactivity;
using ReactiveUI.Avalonia;
using Serilog;

namespace Aurena.UI.Editors;

internal partial class AccentColourSettingsView : ReactiveUserControl<ThemesEditorViewModel>
{
    public AccentColourSettingsView()
    {
        InitializeComponent();

        this.WhenActivated(disposables =>
        {
            Observable
                .FromEventPattern<RoutedEventArgs>(
                    h => AccentSwatchButton.Click += h,
                    h => AccentSwatchButton.Click -= h)
                .SelectMany(_ => Observable.FromAsync(HandleAccentSwatchClickAsync))
                .Subscribe(_ => { }, ex => Log.Logger.Error(ex, "Accent colour picker failed"))
                .DisposeWith(disposables);
        });
    }

    private async Task HandleAccentSwatchClickAsync()
    {
        if (ViewModel is null)
        {
            return;
        }

        var original = ViewModel.CustomAccentColour;

        var result = await MessageDialog.ShowColourPickerAsync(
            this,
            original,
            color => ViewModel.CustomAccentColour = color); // live preview

        // Revert to original if cancelled
        ViewModel.CustomAccentColour = result ?? original;
    }
}