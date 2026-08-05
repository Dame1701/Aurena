// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.UI.Icons;

namespace Aurena.UI;

public interface ILibraryScanAction
{
    string Label { get; }
    string ToolTip { get; }
    IconDescriptor Icon { get; }
    Task ExecuteAsync(CancellationToken cancellationToken = default);
}