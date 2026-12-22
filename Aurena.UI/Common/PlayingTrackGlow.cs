// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Aurena.UI.Common;

/// <summary>
///     A full-bleed pulsing glow placed behind a track row to mark the currently-playing track.
///     It breathes (fades in/out) only while <see cref="IsActive" /> is true; the rest of the time it is
///     invisible. Decoupled from list selection on purpose. Shared by the Album and Retro track lists
///     (and reusable for Podcast/Jukebox/Playlists) — the look and animation live once in
///     Themes/Controls/PlayingTrackGlow.axaml.
/// </summary>
public class PlayingTrackGlow : TemplatedControl
{
    public static readonly StyledProperty<bool> IsActiveProperty =
        AvaloniaProperty.Register<PlayingTrackGlow, bool>(nameof(IsActive));

    public bool IsActive
    {
        get => GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsActiveProperty)
        {
            // The :active pseudo-class is the on/off switch for the keyframe animation in Themes/Controls/PlayingTrackGlow.axaml.
            // Removing it cancels the animation and the opacity snaps back to the base (invisible).
            PseudoClasses.Set(":active", IsActive);
        }
    }
}