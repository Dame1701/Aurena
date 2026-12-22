// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena;

// The shell window's three sizing states, applied by ShellWindowModeController. Full is the completely-resizable
// main window; the two Mini modes are the in-place compact player — collapsed (height-locked, horizontally
// resizable only) and expanded (the insight panel open, freely resizable).
internal enum ShellWindowMode
{
    Full,
    MiniCollapsed,
    MiniExpanded
}