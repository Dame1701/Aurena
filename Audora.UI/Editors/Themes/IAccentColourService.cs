// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Media;

namespace Audora.UI.Editors;

public interface IAccentColourService
{
    /// <summary>Applies a custom colour as the application accent immediately.</summary>
    void ApplyAccent(Color accent);

    /// <summary>Re-applies the system/platform accent, discarding any custom colour.</summary>
    void RevertToSystemAccent();

    /// <summary>Returns the platform accent colour, or null if unavailable.</summary>
    Color? TryReadSystemAccent();
}
