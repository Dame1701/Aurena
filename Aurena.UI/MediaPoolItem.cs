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

    // True for a pool the user is adding that has not been persisted yet: it lives only in the
    // editor list until Save validates it, so an abandoned or invalid draft never reaches the DB.
    public bool IsNew { get; set; }

    // Tooltip for the warning icon shown when the path isn't valid — the reason differs by state:
    // a fresh draft simply hasn't been given a good folder and saved yet, whereas a persisted pool
    // whose path no longer resolves has genuinely lost its folder.
    public string PathStatusMessage => IsNew
        ? "Unsaved — choose a folder that exists, then press Save."
        : "Path does not exist or is not accessible.";

    public string Name { get; set; } = string.Empty;
    public bool IsDefault { get; set; }
}