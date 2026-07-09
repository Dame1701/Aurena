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
            this.RaisePropertyChanged(nameof(IsSkinAccentMode));
            this.RaisePropertyChanged(nameof(IsCustomAccentMode));

            ApplyAccentForMode(value);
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

    public bool IsSkinAccentMode
    {
        get => _selectedAccentMode == AccentMode.Skin;
        set
        {
            if (value)
            {
                SelectedAccentMode = AccentMode.Skin;
            }
        }
    }

    /// <summary>True when the active skin supplies an accent, so the "Skin" accent option is selectable.</summary>
    public bool CanUseSkinAccent => _skinService.SkinAccent is not null;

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
                ApplyAccentForMode(AccentMode.Custom);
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

            this.RaisePropertyChanged(nameof(CanUseSkinAccent));
            AdoptSkinAccent();
        }
    }

    // Applying a skin that carries an accent adopts it, so the user sees the skin as its author intended
    // (re-invoking the setter re-applies even when already in Skin mode, picking up the new skin's accent).
    // A skin with no accent leaves the current mode alone — except Skin mode, which falls back to System
    // since its source just disappeared. Either way, re-resolve "accent"-labelled overrides for the new skin.
    private void AdoptSkinAccent()
    {
        if (_skinService.SkinAccent is not null)
        {
            SelectedAccentMode = AccentMode.Skin;
        }
        else if (_selectedAccentMode == AccentMode.Skin)
        {
            SelectedAccentMode = AccentMode.System;
        }
        else
        {
            ApplyAccentForMode(_selectedAccentMode);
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
        _selectedAccentMode = themeSettings.AccentSource switch
        {
            "Custom" => AccentMode.Custom,
            "Skin" => AccentMode.Skin,
            _ => AccentMode.System
        };

        if (_selectedAccentMode == AccentMode.Custom
            && themeSettings.CustomAccentColour is { } hex
            && TryParseColour(hex, out var saved))
        {
            _customAccentColor = saved;
        }
        else
        {
            _customAccentColor = _accentService.TryReadSystemAccent() ?? Colors.CornflowerBlue;
            if (_selectedAccentMode == AccentMode.Custom)
            {
                _selectedAccentMode = AccentMode.System; // saved custom colour missing or invalid
            }
        }

        // A persisted "Skin" source is only valid while the active skin actually supplies an accent.
        if (_selectedAccentMode == AccentMode.Skin && _skinService.SkinAccent is null)
        {
            _selectedAccentMode = AccentMode.System;
        }

        ApplyAccentForMode(_selectedAccentMode);
    }

    // The single funnel for every accent change: apply the colour, then re-layer the active skin's colour
    // overrides on top so any "accent"-labelled ones track it. Both run on the UI thread (VM setters + ctor).
    private void ApplyAccentForMode(AccentMode mode)
    {
        var accent = mode switch
        {
            AccentMode.Custom => _customAccentColor,
            AccentMode.Skin => _skinService.SkinAccent ?? SystemAccent(),
            _ => SystemAccent()
        };

        _accentService.ApplyAccent(accent);
        _skinService.ReapplyOverlay(accent);
    }

    private Color SystemAccent() => _accentService.TryReadSystemAccent() ?? Colors.CornflowerBlue;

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
    Custom = 2,
    Skin = 3
}