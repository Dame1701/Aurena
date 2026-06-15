// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.TypedIds;
using ReactiveUI;

namespace Aurena.UI;

public class MediaPoolItem : ReactiveObject, IMediaPoolSortable
{
    public MediaPoolId Id { get; set; }
    public string RootPath { get; set; } = string.Empty;

    public bool IsPathValid
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    public string Name { get; set; } = string.Empty;
    public bool IsDefault { get; set; }
}