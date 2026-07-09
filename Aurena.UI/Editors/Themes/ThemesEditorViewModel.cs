// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Linq;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.UI.Icons;
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;

namespace Aurena.UI.Editors;

public class ThemesEditorViewModel : EditorViewModel
{
    private const string DefaultSkinName = "Default";

    private readonly IAccentColourService _accentService;
    private readonly ObservableAsPropertyHelper<IBrush> _customAccentBrush;
    private readonly IMemoryMessageBus _messageBus;
    private readonly ISkinService _skinService;
    private Color _customAccentColor;
    private AccentMode _selectedAccentMode;
    private ThemeMode _selectedMode;
    private string _selectedSkin = DefaultSkinName;

    public ThemesEditorViewModel(
        IMemoryMessageBus messageBus,
        IAccentColourService accentService,
        ISkinService skinService,
        ThemeSettings themeSettings)
    {
        _messageBus = messageBus;
        _accentService = accentService;
        _skinService = skinService;

        RestorePersistedThemeMode(themeSettings);
        RestorePersistedAccent(themeSettings);
        RestorePersistedSkin(themeSettings);

        _customAccentBrush = this.WhenAnyValue(x => x.CustomAccentColor)
            .Select(c => (IBrush)new SolidColorBrush(c))
            .ToProperty(this, x => x.CustomAccentBrush);
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.CircleHalfTilt;
    public override string FriendlyName => "Themes";
    public override string EditorName => "Themes";

    // ── Theme mode ───────────────────────────────────────────────────────

    internal ThemeMode SelectedMode
    {
        get => _selectedMode;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedMode, value);
            this.RaisePropertyChanged(nameof(IsSystemMode));
            this.RaisePropertyChanged(nameof(IsLightMode));
            this.RaisePropertyChanged(nameof(IsDarkMode));
            ApplyThemeVariant(value);
            PublishSettings();
        }
    }

    public bool IsSystemMode
    {
        get => _selectedMode == ThemeMode.System;
        set
        {
            if (value)
            {
                SelectedMode = ThemeMode.System;
            }
        }
    }

    public bool IsLightMode
    {
        get => _selectedMode == ThemeMode.Light;
        set
        {
            if (value)
            {
                SelectedMode = ThemeMode.Light;
            }
        }
    }

    public bool IsDarkMode
    {
        get => _selectedMode == ThemeMode.Dark;
        set
        {
            if (value)
            {
                SelectedMode = ThemeMode.Dark;
            }
        }
    }

    // ── Accent mode ──────────────────────────────────────────────────────

    internal AccentMode SelectedAccentMode
    {
        get => _selectedAccentMode;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedAccentMode, value);
            this.RaisePropertyChanged(nameof(IsSystemAccentMode));
            this.RaisePropertyChanged(nameof(IsCustomAccentMode));

            if (value == AccentMode.System)
            {
                _accentService.RevertToSystemAccent();
            }
            else
            {
                _accentService.ApplyAccent(_customAccentColor);
            }

            PublishSettings();
        }
    }

    public bool IsSystemAccentMode
    {
        get => _selectedAccentMode == AccentMode.System;
        set
        {
            if (value)
            {
                SelectedAccentMode = AccentMode.System;
            }
        }
    }

    public bool IsCustomAccentMode
    {
        get => _selectedAccentMode == AccentMode.Custom;
        set
        {
            if (value)
            {
                SelectedAccentMode = AccentMode.Custom;
            }
        }
    }

    public Color CustomAccentColor
    {
        get => _customAccentColor;
        set
        {
            this.RaiseAndSetIfChanged(ref _customAccentColor, value);

            if (_selectedAccentMode == AccentMode.Custom)
            {
                _accentService.ApplyAccent(value);
                PublishSettings();
            }
        }
    }

    public IBrush CustomAccentBrush => _customAccentBrush.Value;

    // ── Skin ─────────────────────────────────────────────────────────────

    public IReadOnlyList<string> AvailableSkins => _skinService.AvailableSkins;

    public string SelectedSkin
    {
        get => _selectedSkin;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedSkin, value);
            _skinService.Apply(value);
            _messageBus.Publish(new SkinSettingsChangedEvent(
                string.Equals(value, DefaultSkinName, StringComparison.Ordinal) ? null : value));
        }
    }

    private void RestorePersistedSkin(ThemeSettings themeSettings)
    {
        // The skin itself was already applied at startup (App.ShowMainWindowAsync); only reflect the
        // selection here so the combo shows it without re-applying.
        _selectedSkin = themeSettings.SkinName is { } name && _skinService.AvailableSkins.Contains(name)
            ? name
            : DefaultSkinName;
    }

    private void RestorePersistedThemeMode(ThemeSettings themeSettings)
    {
        _selectedMode = Enum.TryParse<ThemeMode>(themeSettings.Mode, out var mode)
            ? mode
            : ThemeMode.Dark;

        // Apply at Application level so it works before the main window exists
        ApplyThemeVariant(_selectedMode);
    }

    private void RestorePersistedAccent(ThemeSettings themeSettings)
    {
        _selectedAccentMode = themeSettings.AccentSource == "Custom"
            ? AccentMode.Custom
            : AccentMode.System;

        if (_selectedAccentMode == AccentMode.Custom
            && themeSettings.CustomAccentColour is { } hex
            && TryParseColour(hex, out var saved))
        {
            _customAccentColor = saved;
            _accentService.ApplyAccent(_customAccentColor);
        }
        else
        {
            _customAccentColor = _accentService.TryReadSystemAccent() ?? Colors.CornflowerBlue;
            _selectedAccentMode = AccentMode.System;
            _accentService.RevertToSystemAccent();
        }
    }

    // ── Private helpers ──────────────────────────────────────────────────

    private static void ApplyThemeVariant(ThemeMode mode)
    {
        if (Application.Current is null)
        {
            return;
        }

        Application.Current.RequestedThemeVariant = mode switch
        {
            ThemeMode.System => ThemeVariant.Default,
            ThemeMode.Light => ThemeVariant.Light,
            ThemeMode.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Dark
        };
    }

    private void PublishSettings()
    {
        _messageBus.Publish(new ThemeSettingsChangedEvent(
            _selectedMode.ToString(),
            _selectedAccentMode.ToString(),
            _selectedAccentMode == AccentMode.Custom
                ? $"#{_customAccentColor.R:X2}{_customAccentColor.G:X2}{_customAccentColor.B:X2}"
                : null));
    }

    private static bool TryParseColour(string hex, out Color color)
    {
        try
        {
            color = Color.Parse(hex);
            return true;
        }
        catch
        {
            color = default;
            return false;
        }
    }
}

internal enum ThemeMode
{
    System = 1,
    Light = 2,
    Dark = 3
}

internal enum AccentMode
{
    System = 1,
    Custom = 2
}