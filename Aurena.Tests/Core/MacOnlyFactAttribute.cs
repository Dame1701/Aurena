// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Tests.Core;

/// <summary>
///     A <see cref="FactAttribute" /> that reports the test as <em>skipped</em> off macOS, for tests whose
///     fixture is a macOS path shape (an <c>.app</c> bundle) that other platforms' path APIs do not read the same way.
/// </summary>
internal sealed class MacOnlyFactAttribute : FactAttribute
{
    public MacOnlyFactAttribute()
    {
        if (!OperatingSystem.IsMacOS())
        {
            Skip = "uses a macOS app-bundle path";
        }
    }
}
