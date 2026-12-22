// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;

namespace Aurena.UI.Common;

/// <summary>
///     A <see cref="SectionPanel" /> fronted by an enable switch: the section's controls (its
///     <see cref="ContentControl.Content" />) are disabled — but still show their saved values — while
///     <see cref="IsFeatureEnabled" /> is <c>false</c>. Centralises the "master switch greys out the
///     section" pattern used by AudioMuse, Remote Web, Subsonic and the Assistant so every toggleable
///     settings section looks and behaves identically.
/// </summary>
/// <remarks>
///     Pair with <see cref="ViewModelBase.OnFeatureToggled" /> in the bound view-model so flipping the
///     switch off also persists the disabled state (the section's own Save/Apply button is inside the
///     disabled content, so it can't be clicked once off).
/// </remarks>
public class ToggleableSection : ContentControl
{
    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<ToggleableSection, string>(nameof(Title), string.Empty);

    /// <summary>Grey helper text on the enable row explaining what the feature does.</summary>
    public static readonly StyledProperty<string> ToggleDescriptionProperty =
        AvaloniaProperty.Register<ToggleableSection, string>(nameof(ToggleDescription), string.Empty);

    /// <summary>
    ///     The master switch. Two-way by default so a bare <c>IsFeatureEnabled="{Binding Enabled}"</c>
    ///     round-trips the switch back to the view-model.
    /// </summary>
    public static readonly StyledProperty<bool> IsFeatureEnabledProperty =
        AvaloniaProperty.Register<ToggleableSection, bool>(
            nameof(IsFeatureEnabled), defaultBindingMode: BindingMode.TwoWay);

    public string Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string ToggleDescription
    {
        get => GetValue(ToggleDescriptionProperty);
        set => SetValue(ToggleDescriptionProperty, value);
    }

    public bool IsFeatureEnabled
    {
        get => GetValue(IsFeatureEnabledProperty);
        set => SetValue(IsFeatureEnabledProperty, value);
    }
}