// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using Audora.UI.Common;
using Audora.UI.Reactive;
using Avalonia.Interactivity;
using ReactiveUI;
using ReactiveUI.Avalonia;
using Serilog;

namespace Audora.UI.Editors;

public partial class AccentColourSettingsView : ReactiveUserControl<ThemesEditorViewModel>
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

        var original = ViewModel.CustomAccentColor;

        var result = await MessageDialog.ShowColourPickerAsync(
            this,
            original,
            color => ViewModel.CustomAccentColor = color); // live preview

        // Revert to original if cancelled
        ViewModel.CustomAccentColor = result ?? original;
    }
}