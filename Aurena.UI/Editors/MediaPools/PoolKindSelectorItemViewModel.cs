// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Avalonia;
using ReactiveUI;

namespace Aurena.UI.Editors;

/// <summary>
///     One toggle in the media-pool type selector strip. Mirrors the encoding-profiles format selector:
///     exposes <see cref="IsSelected" /> for the <c>ToggleRadioButton</c> to bind, and pre-computed
///     <see cref="CornerRadius" /> / <see cref="BorderThickness" /> so the segmented-button styling is set
///     through bindable properties (Avalonia can't bind style classes).
/// </summary>
public sealed class PoolKindSelectorItemViewModel : ViewModelBase
{
    private readonly Action<PoolKind> _onSelected;

    public PoolKindSelectorItemViewModel(
        PoolKind kind, string displayName, Action<PoolKind> onSelected, bool isFirst, bool isLast)
    {
        Kind = kind;
        DisplayName = displayName;
        _onSelected = onSelected;
        CornerRadius = (isFirst, isLast) switch
        {
            (true, true) => new CornerRadius(5),
            (true, false) => new CornerRadius(5, 0, 0, 5),
            (false, true) => new CornerRadius(0, 5, 5, 0),
            _ => new CornerRadius(0)
        };
        BorderThickness = (isFirst, isLast) switch
        {
            (true, true) => new Thickness(0),
            (true, false) => new Thickness(0, 0, 0.5, 0),
            (false, true) => new Thickness(0.5, 0, 0, 0),
            _ => new Thickness(0.5, 0, 0.5, 0)
        };
    }

    public PoolKind Kind { get; }
    public string DisplayName { get; }
    public CornerRadius CornerRadius { get; }
    public Thickness BorderThickness { get; }

    public bool IsSelected
    {
        get;
        set
        {
            var old = field;
            this.RaiseAndSetIfChanged(ref field, value);
            // Fire only on the false→true edge so re-syncing the strip to the current kind doesn't loop.
            if (value && !old)
            {
                _onSelected(Kind);
            }
        }
    }
}