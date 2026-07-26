// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using Aurena.UI.Common;
using Aurena.UI.Reactive;
using Avalonia.Interactivity;
using ReactiveUI.Avalonia;
using Serilog;

namespace Aurena.UI.Editors;

internal partial class AppearanceSettingsView : ReactiveUserControl<ThemesEditorViewModel>
{
    public AppearanceSettingsView()
    {
        InitializeComponent();

        this.WhenActivated(disposables =>
        {
            Observable
                .FromEventPattern<RoutedEventArgs>(
                    h => ResetSkinsButton.Click += h,
                    h => ResetSkinsButton.Click -= h)
                .SelectMany(_ => Observable.FromAsync(HandleResetSkinsClickAsync))
                .Subscribe(_ => { }, ex => Log.Logger.Error(ex, "Reset built-in skins failed"))
                .DisposeWith(disposables);
        });
    }

    private async Task HandleResetSkinsClickAsync()
    {
        if (ViewModel is null)
        {
            return;
        }

        var restored = ViewModel.ResetBundledSkins();
        var summary = restored > 0
            ? $"Restored {restored} built-in skin{(restored == 1 ? string.Empty : "s")}."
            : "No built-in skins were found to restore.";

        await MessageDialog.ShowAsync(
            this,
            "Built-in skins reset",
            $"{summary} You may need to restart Aurena for all changes to take effect.");
    }
}