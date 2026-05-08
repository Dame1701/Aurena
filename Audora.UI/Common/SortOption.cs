// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Audora.UI.Icons;
using ReactiveUI;

namespace Audora.UI.Common;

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