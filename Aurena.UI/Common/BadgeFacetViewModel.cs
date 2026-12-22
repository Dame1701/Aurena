// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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

    private const double DimmedChipOpacity = 0.35;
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
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsInteractive));
            this.RaisePropertyChanged(nameof(ChipOpacity));
        }
    }

    // False when the other axis's current selection excludes this badge (no item carries both). Such a chip is
    // dimmed and made inert rather than removed, so the strip keeps a stable layout — the removed-chip reflow is
    // what made the two groups shift around. Set by BadgeFacetGroups on each re-refine; defaults to available.
    public bool IsAvailable
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsInteractive));
            this.RaisePropertyChanged(nameof(ChipOpacity));
        }
    } = true;

    // A chip is interactive when it's available or already selected — a selected chip must stay full-strength and
    // toggle-off-able even when the other axis would now exclude it (the OR-within-axis case).
    public bool IsInteractive => IsAvailable || IsSelected;

    // The chip's target opacity; the strip animates a DoubleTransition to it so a chip fades down/up smoothly as
    // its availability changes rather than snapping.
    public double ChipOpacity => IsInteractive ? 1.0 : DimmedChipOpacity;

    public ICommand ToggleCommand { get; }

    private void Toggle()
    {
        IsSelected = !IsSelected;
        _onToggled();
    }
}