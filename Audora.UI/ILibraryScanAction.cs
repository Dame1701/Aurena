// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.UI;

public interface ILibraryScanAction
{
    string Label { get; }
    string ToolTip { get; }
    Task ExecuteAsync(CancellationToken cancellationToken = default);
}
