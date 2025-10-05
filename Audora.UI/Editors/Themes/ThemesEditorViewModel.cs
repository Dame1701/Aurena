// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.MessageBus;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Material.Icons;
using ReactiveUI;
using Splat.ModeDetection;

namespace Audora.UI.Editors;

public class ThemesEditorViewModel : EditorViewModel
{
    public override MaterialIconKind Icon => MaterialIconKind.ThemeLightDark;
    public override string FriendlyName => "Themes";
    public override string EditorName => "Themes";

    public ThemesEditorViewModel(IMemoryMessageBus messageBus)
    {
    }

    private ThemeMode _selectedMode;

    public ThemeMode SelectedMode
    {
        get => _selectedMode;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedMode, value);
            UpdateThemeMode();
        }
    }

    private void UpdateThemeMode()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var app = desktop.MainWindow;
            if (app is null)
            {
                return;
            }

            app.RequestedThemeVariant = _selectedMode switch
            {
                ThemeMode.System => ThemeVariant.Default,
                ThemeMode.Light => ThemeVariant.Light,
                ThemeMode.Dark => ThemeVariant.Dark,
                _ => app.RequestedThemeVariant
            };
        }
    }
}

public enum ThemeMode
{
    System = 1,
    Light = 2,
    Dark = 3
}