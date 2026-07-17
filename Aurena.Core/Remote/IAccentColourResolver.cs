// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Remote;

/// <summary>
///     Resolves the application's effective accent colour as a #RRGGBB string for
///     non-Avalonia consumers such as the Remote web UI. Maps the user's theme choice
///     (System → platform accent, Custom → chosen colour) to a single hex value.
/// </summary>
public interface IAccentColourResolver
{
    string GetAccentHex();
}