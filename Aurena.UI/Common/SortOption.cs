// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Aurena.UI.Icons;
using ReactiveUI;

namespace Aurena.UI.Common;

public class SortOption : ReactiveObject
{
    public required string Label { get; init; }
    public required string Tooltip { get; init; }
    public required IconDescriptor IconKind { get; init; }
    public ICommand SelectCommand { get; set; } = null!;

    public bool IsActive
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }
}