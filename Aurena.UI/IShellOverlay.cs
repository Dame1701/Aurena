// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.UI;

/// <summary>
///     A view-model that contributes a full-window overlay layer to the main window, stacked above
///     the player/editor/plugins grid. A plugin registers its view-model as an <c>IShellOverlay</c>
///     (plus a global DataTemplate mapping it to a view) to surface a chrome-level overlay — e.g. the
///     kiosk system controls — without the shell knowing the feature exists. Remove the plugin and the
///     overlay simply isn't contributed.
/// </summary>
public interface IShellOverlay;