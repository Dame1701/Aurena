// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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

    // "Auto" follows the active skin's suggested scale (a null persisted value); the rest are explicit zooms.
    private const string AutoScaleLabel = "Auto";

    private static readonly IReadOnlyList<(string Label, double? Value)> UiScaleChoices =
    [
        (AutoScaleLabel, null),
        ("90%", 0.9),
        ("100%", 1.0),
        ("110%", 1.1),
        ("125%", 1.25)
    ];

    private readonly IAccentColourService _accentService;
    private readonly ObservableAsPropertyHelper<IBrush> _customAccentBrush;
    private readonly IMemoryMessageBus _messageBus;
    private readonly ISkinImporter _skinImporter;
    private readonly ISkinService _skinService;
    private readonly IThemeTransitionService _transition;
    private Color _customAccentColour;
    private AccentMode _selectedAccentMode;
    private ThemeMode _selectedMode;
    private string _selectedSkin = DefaultSkinName;
    private string _selectedUiScale = AutoScaleLabel;
    private double _vuBarPitch = ThemeSettings.DefaultVuBarPitch;

    public ThemesEditorViewModel(
        IMemoryMessageBus messageBus,
        IAccentColourService accentService,
        ISkinService skinService,
        ISkinImporter skinImporter,
        IThemeTransitionService transition,
        ThemeSettings themeSettings)
    {
        _messageBus = messageBus;
        _accentService = accentService;
        _skinService = skinService;
        _skinImporter = skinImporter;
        _transition = transition;

        RestorePersistedThemeMode(themeSettings);
        RestorePersistedAccent(themeSettings);
        RestorePersistedSkin(themeSettings);
        RestorePersistedUiScale(themeSettings);
        RestorePersistedVuBarPitch(themeSettings);

        _customAccentBrush = this.WhenAnyValue(x => x.CustomAccentColour)
            .Select(c => (IBrush)new SolidColorBrush(c))
            .ToProperty(this, x => x.CustomAccentBrush);

        // Both the service (singleton) and this VM (singleton) live for the app's lifetime, so a plain
        // subscription needs no teardown. Both events fire on the UI thread (combo setter or the skin
        // service's UI-marshalled live reload), so a direct raise is safe.
        _skinService.SkinChanged += OnSkinChanged;
        _skinService.AvailableSkinsChanged += OnAvailableSkinsChanged;
        RefreshSkinError();
        EnforceSupportedMode();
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
            _transition.Run(() => ApplyThemeVariant(value));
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

    /// <summary>Whether the Light mode button is selectable — false when the active skin is dark-only.</summary>
    public bool CanUseLightMode => _skinService.SkinSupportsLight;

    /// <summary>Whether the Dark mode button is selectable — false when the active skin is light-only.</summary>
    public bool CanUseDarkMode => _skinService.SkinSupportsDark;

    /// <summary>
    ///     Whether the System (auto-switch) button is selectable — only when the active skin supports both
    ///     variants, since a single-mode skin has nothing to switch between.
    /// </summary>
    public bool CanUseSystemMode => _skinService.SkinSupportsLight && _skinService.SkinSupportsDark;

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

            _transition.Run(() => ApplyAccentForMode(value));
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

    public Color CustomAccentColour
    {
        get => _customAccentColour;
        set
        {
            this.RaiseAndSetIfChanged(ref _customAccentColour, value);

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

    /// <summary>True when the active skin failed to load, so the Appearance editor shows a warning.</summary>
    public bool HasSkinError
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>A one-line description of the skin-load failure shown beside the picker, or null when clean.</summary>
    public string? SkinErrorSummary
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>
    ///     Session-only authoring aid: when on, edits to a skin's files re-apply it live. Deliberately not
    ///     persisted, so it always starts off after a relaunch.
    /// </summary>
    public bool LiveReloadEnabled
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            _skinService.SetLiveReloadEnabled(value);
        }
    }

    public string SelectedSkin
    {
        get => _selectedSkin;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedSkin, value);

            // Apply + accent adoption are the visual change, cross-faded together; AdoptSkinAccent may set
            // SelectedAccentMode, whose own transition runs inline (guarded) since we're already at the trough.
            _transition.Run(() =>
            {
                _skinService.Apply(value);
                this.RaisePropertyChanged(nameof(CanUseSkinAccent));
                AdoptSkinAccent();
            });

            // Persistence is order-independent of the fade, so publish immediately.
            _messageBus.Publish(new SkinSettingsChangedEvent(
                string.Equals(value, DefaultSkinName, StringComparison.Ordinal) ? null : value));
        }
    }

    // ── UI scale ─────────────────────────────────────────────────────────

    public IReadOnlyList<string> UiScaleOptions { get; } = UiScaleChoices.Select(c => c.Label).ToList();

    /// <summary>
    ///     The chosen UI zoom. "Auto" defers to the active skin. A change is persisted but applied only on the
    ///     next launch (the size tokens bake into views at load), so selecting one raises
    ///     <see cref="UiScaleRestartRequired" />.
    /// </summary>
    public string SelectedUiScale
    {
        get => _selectedUiScale;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedUiScale, value);
            var scale = UiScaleChoices.FirstOrDefault(c => c.Label == value).Value;
            _messageBus.Publish(new UiScaleSettingsChangedEvent(scale));
            UiScaleRestartRequired = true;
        }
    }

    /// <summary>True once the user changes the UI scale this session, so the view can prompt for a relaunch.</summary>
    public bool UiScaleRestartRequired
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // ── VU meter ─────────────────────────────────────────────────────────

    /// <inheritdoc cref="ThemeSettings.MinVuBarPitch" />
    public double VuBarPitchMinimum => ThemeSettings.MinVuBarPitch;

    /// <inheritdoc cref="ThemeSettings.MaxVuBarPitch" />
    public double VuBarPitchMaximum => ThemeSettings.MaxVuBarPitch;

    /// <summary>
    ///     Width in DIPs of one bar in the transport's VU meter. Narrower bars mean more of them; the meter
    ///     sizes its count from its own width, so the count also grows with the window. Applied live.
    /// </summary>
    public double VuBarPitch
    {
        get => _vuBarPitch;
        set
        {
            var clamped = Math.Clamp(value, ThemeSettings.MinVuBarPitch, ThemeSettings.MaxVuBarPitch);
            this.RaiseAndSetIfChanged(ref _vuBarPitch, clamped);

            // The default is persisted as absent, so a user who lands back on it inherits any future change
            // to it rather than being pinned to today's value.
            _messageBus.Publish(new VuBarPitchChangedEvent(
                Math.Abs(clamped - ThemeSettings.DefaultVuBarPitch) < 0.001 ? null : clamped));
        }
    }

    /// <summary>
    ///     Restores the built-in skins to their shipped state (user-authored skins are kept) and returns how
    ///     many were restored. The view shows a standard dialog with the outcome + a restart prompt.
    /// </summary>
    public int ResetBundledSkins()
    {
        var restored = _skinService.ResetBundledSkins();
        this.RaisePropertyChanged(nameof(AvailableSkins));
        return restored;
    }

    /// <summary>
    ///     Re-reads the skins folder: new skins join the picker, deleted ones leave it (a deleted active skin
    ///     falls back to Default), and the active skin's edited files re-apply. The accent mode is kept, but
    ///     re-resolved so an edited skin accent shows.
    /// </summary>
    public void RefreshSkins()
    {
        _transition.Run(() =>
        {
            _skinService.Rescan();
            this.RaisePropertyChanged(nameof(CanUseSkinAccent));
            ApplyAccentForMode(_selectedAccentMode);
        });
    }

    /// <summary>
    ///     Imports a downloaded <c>.skin</c> pack, then — on success — refreshes the picker and selects the
    ///     new skin so it applies immediately. Re-importing the active skin (an overwrite) re-applies it in
    ///     place, since the selection itself hasn't changed. The result is returned so the view can report the
    ///     outcome; a failed import leaves the current appearance untouched.
    /// </summary>
    public async Task<SkinImportResult> ImportSkinAsync(string sourceFilePath)
    {
        var result = await _skinImporter.ImportAsync(sourceFilePath);
        if (!result.Success || result.SkinName is not { } name)
        {
            return result;
        }

        // The import ran on a background thread; marshal the picker refresh + apply onto the UI thread.
        await RunOnUi(() =>
        {
            _skinService.RefreshAvailableSkins();
            this.RaisePropertyChanged(nameof(AvailableSkins));

            if (string.Equals(_selectedSkin, name, StringComparison.Ordinal))
            {
                // Same selection (an overwrite): the setter would no-op, so re-apply the new files by hand.
                _transition.Run(() =>
                {
                    _skinService.Apply(name);
                    this.RaisePropertyChanged(nameof(CanUseSkinAccent));
                    AdoptSkinAccent();
                });
            }
            else
            {
                SelectedSkin = name;
            }
        });

        return result;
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

    // The skins folder gained or lost a skin. Refresh the picker, and if the selected skin was the one just
    // removed on disk, drop back to Default so the combo doesn't point at a vanished entry (mirroring the
    // service falling the active skin back to Default). Setting SelectedSkin re-applies + persists Default.
    private void OnAvailableSkinsChanged(object? sender, EventArgs e)
    {
        this.RaisePropertyChanged(nameof(AvailableSkins));

        if (!string.Equals(_selectedSkin, DefaultSkinName, StringComparison.Ordinal)
            && !_skinService.AvailableSkins.Contains(_selectedSkin))
        {
            SelectedSkin = DefaultSkinName;
        }
    }

    // Fires after every apply (combo switch or a live file-edit reload); a reload can change both the load
    // outcome and whether the active skin now offers an accent, so refresh both.
    private void OnSkinChanged(object? sender, EventArgs e)
    {
        RefreshSkinError();
        this.RaisePropertyChanged(nameof(CanUseSkinAccent));
        this.RaisePropertyChanged(nameof(CanUseLightMode));
        this.RaisePropertyChanged(nameof(CanUseDarkMode));
        this.RaisePropertyChanged(nameof(CanUseSystemMode));
        EnforceSupportedMode();
    }

    // A single-mode skin can't run in the variant it doesn't support, nor auto-switch via System, so force the
    // one it does support. A skin that supports both leaves the current mode untouched.
    private void EnforceSupportedMode()
    {
        if (_skinService.SkinSupportsLight && _skinService.SkinSupportsDark)
        {
            return;
        }

        var target = _skinService.SkinSupportsDark ? ThemeMode.Dark : ThemeMode.Light;
        if (_selectedMode != target)
        {
            SelectedMode = target;
        }
    }

    private void RefreshSkinError()
    {
        var error = _skinService.LastError;
        HasSkinError = error is not null;
        SkinErrorSummary = error is null ? null : FormatSkinError(error);
    }

    private static string FormatSkinError(SkinLoadError error)
    {
        var location = error.Line is { } line
            ? $" (line {line}{(error.Position is { } position ? $", position {position}" : string.Empty)})"
            : string.Empty;
        return $"Skin '{error.SkinName}' failed to load{location}: {error.Message}";
    }

    private void RestorePersistedSkin(ThemeSettings themeSettings)
    {
        // The skin itself was already applied at startup (App.ShowMainWindowAsync); only reflect the
        // selection here so the combo shows it without re-applying.
        _selectedSkin = themeSettings.SkinName is { } name && _skinService.AvailableSkins.Contains(name)
            ? name
            : DefaultSkinName;
    }

    private void RestorePersistedUiScale(ThemeSettings themeSettings)
    {
        // Reflect the persisted scale without publishing or flagging a restart — it is already in effect.
        _selectedUiScale = themeSettings.UiScale is { } scale
            ? UiScaleChoices.FirstOrDefault(c => c.Value is { } v && Math.Abs(v - scale) < 0.001).Label ?? AutoScaleLabel
            : AutoScaleLabel;
    }

    private void RestorePersistedVuBarPitch(ThemeSettings themeSettings)
    {
        // Reflect the persisted width without publishing — it is already in effect.
        _vuBarPitch = Math.Clamp(
            themeSettings.VuBarPitch ?? ThemeSettings.DefaultVuBarPitch,
            ThemeSettings.MinVuBarPitch,
            ThemeSettings.MaxVuBarPitch);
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
            _customAccentColour = saved;
        }
        else
        {
            _customAccentColour = _accentService.TryReadSystemAccent() ?? Colors.CornflowerBlue;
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
            AccentMode.Custom => _customAccentColour,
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
                ? $"#{_customAccentColour.R:X2}{_customAccentColour.G:X2}{_customAccentColour.B:X2}"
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