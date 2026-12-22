// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using ReactiveUI;

namespace Aurena.UI.Editors;

/// <summary>One tickable preset in the Manual-mode multi-select. Ticking blends it into the curve.</summary>
internal sealed class PresetOption(string name, bool isSelected, Action<PresetOption> onToggled) : ReactiveObject
{
    private bool _isSelected = isSelected;

    // Backing field directly so seeding the saved selection at startup doesn't fire the callback.

    public string Name { get; } = name;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            this.RaiseAndSetIfChanged(ref _isSelected, value);
            onToggled(this);
        }
    }

    /// <summary>Tick/untick from code (e.g. clearing on a manual drag) without firing the callback.</summary>
    public void SetSelectedSilent(bool selected)
        => this.RaiseAndSetIfChanged(ref _isSelected, selected, nameof(IsSelected));
}