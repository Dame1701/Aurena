// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Material.Icons;

namespace Audora.UI;

public interface ILibraryScanAction
{
    string Label { get; }
    string ToolTip { get; }
    MaterialIconKind Icon { get; }
    Task ExecuteAsync(CancellationToken cancellationToken = default);
}
