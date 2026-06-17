// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI.Icons;

namespace Aurena.UI;

public interface ILibraryScanAction
{
    string Label { get; }
    string ToolTip { get; }
    IconDescriptor Icon { get; }
    Task ExecuteAsync(CancellationToken cancellationToken = default);
}