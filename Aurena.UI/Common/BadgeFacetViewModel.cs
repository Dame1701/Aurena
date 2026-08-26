// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Aurena.Extensibility;
using ReactiveUI;

namespace Aurena.UI.Common;

// One toggleable badge chip in a filter strip, shared by every badge filter (the global search strip and the
// retro grid strip). Carries the MediaBadge (so it renders and colours like every other badge) and its
// selected state; toggling flips the selection and asks the owner to re-narrow its results. IsSelected is only
// ever written from the toggle command (already on the UI thread), so a plain ReactiveObject is enough.
public sealed class BadgeFacetViewModel : ReactiveObject
{
    private readonly Action _onToggled;

    public BadgeFacetViewModel(MediaBadge badge, bool isSelected, Action onToggled)
    {
        Badge = badge;
        _onToggled = onToggled;
        IsSelected = isSelected;
        ToggleCommand = ReactiveCommand.Create(Toggle);
    }

    public MediaBadge Badge { get; }

    public bool IsSelected
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ICommand ToggleCommand { get; }

    private void Toggle()
    {
        IsSelected = !IsSelected;
        _onToggled();
    }
}
