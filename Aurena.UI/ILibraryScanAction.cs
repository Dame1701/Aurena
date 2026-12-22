// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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