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

    // True for a pool the user is adding that has not been persisted yet: it lives only in the
    // editor list until Save validates it, so an abandoned or invalid draft never reaches the DB.
    public bool IsNew { get; set; }
}