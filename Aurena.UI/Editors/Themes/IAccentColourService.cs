// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Media;

namespace Aurena.UI.Editors;

public interface IAccentColourService
{
    /// <summary>Applies a custom colour as the application accent immediately.</summary>
    void ApplyAccent(Color accent);

    /// <summary>Returns the platform accent colour, or null if unavailable.</summary>
    Color? TryReadSystemAccent();
}