// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.UI;

/// <summary>
///     An optional system menu contributed by a plugin (currently the kiosk appliance controls). When a
///     plugin registers one, the host's chrome bar shows a trigger button for it; <see cref="Toggle" />
///     opens or closes the plugin's own overlay menu (the flyout still lives in the plugin as an
///     <see cref="IShellOverlay" />). Drop the contributing plugin and both the trigger and the menu go —
///     the host resolves this optionally, exactly like <c>IShellOverlay</c>.
/// </summary>
public interface IShellSystemMenu
{
    void Toggle();
}
