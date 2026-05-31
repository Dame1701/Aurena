// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;
using ReactiveUI;

namespace Audora.UI;

public class MediaPoolItem : ReactiveObject
{
    public MediaPoolId Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string RootPath { get; set; } = string.Empty;
    public bool IsDefault { get; set; }

    public bool IsPathValid
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;
}