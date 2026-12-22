// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Controls;

namespace Aurena;

// The mini player's AI lane + insight panel, shown in the main window's in-place compact mode. The transport
// lives outside this control (the main window already has one), so this is just the assistant surface.
internal partial class MiniPlayerView : UserControl
{
    public MiniPlayerView()
    {
        InitializeComponent();
    }

    // The expandable insight panel, handed to the hosting window's ShellWindowModeController so it can grow the
    // window to fit when the panel opens.
    internal Border InsightPanel => InsightPanelBorder;
}