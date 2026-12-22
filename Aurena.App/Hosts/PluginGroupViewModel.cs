// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI;

namespace Aurena;

/// <summary>
///     One cluster of plugin-tab icons in the top strip (see the '|' divider markers in the
///     <c>Shell:PluginTabOrder</c> config). A thin wrapper so the strip's outer icon list can bind each
///     cluster's plugins with a compiled binding, with a vertical divider drawn before every cluster but
///     the first — the horizontal mirror of the editor strip's <see cref="EditorGroupViewModel" />.
/// </summary>
public sealed class PluginGroupViewModel(IReadOnlyList<MediaPluginViewModel> plugins, bool showSeparator)
{
    public IReadOnlyList<MediaPluginViewModel> Plugins { get; } = plugins;

    // A themed vertical divider is drawn before every cluster except the first, marking the boundary
    // between groups.
    public bool ShowSeparator { get; } = showSeparator;
}