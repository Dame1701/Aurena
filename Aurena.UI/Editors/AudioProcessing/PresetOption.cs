// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;

namespace Aurena.UI.Editors;

/// <summary>One tickable preset in the Manual-mode multi-select. Ticking blends it into the curve.</summary>
internal sealed class PresetOption : ReactiveObject
{
    private readonly Action<PresetOption> _onToggled;
    private bool _isSelected;

    public PresetOption(string name, bool isSelected, Action<PresetOption> onToggled)
    {
        Name = name;
        _onToggled = onToggled;
        // Backing field directly so seeding the saved selection at startup doesn't fire the callback.
        _isSelected = isSelected;
    }

    public string Name { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            this.RaiseAndSetIfChanged(ref _isSelected, value);
            _onToggled(this);
        }
    }

    /// <summary>Tick/untick from code (e.g. clearing on a manual drag) without firing the callback.</summary>
    public void SetSelectedSilent(bool selected)
        => this.RaiseAndSetIfChanged(ref _isSelected, selected, nameof(IsSelected));
}
