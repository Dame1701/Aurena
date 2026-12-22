// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Editors;

namespace Aurena;

/// <summary>
///     One spaced cluster of settings-editor icons at the bottom of the editor strip (see
///     <see cref="EditorGroup" />). A thin wrapper so the strip's outer icon list can bind each cluster's
///     editors with a compiled binding.
/// </summary>
public sealed class EditorGroupViewModel(IReadOnlyList<EditorViewModel> editors, bool showSeparator)
{
    public IReadOnlyList<EditorViewModel> Editors { get; } = editors;

    // A themed divider line is drawn above every cluster except the first, marking the boundary between groups.
    public bool ShowSeparator { get; } = showSeparator;
}