// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Linux.Tests;

// MPRIS only ever runs on a Unix desktop, and its artwork paths are Unix paths turned into file:// URIs.
// Windows rejects "/art/cover.jpg" as a URI, so these tests describe behaviour that cannot occur there
// rather than behaviour that is broken there.
internal sealed class NotOnWindowsFactAttribute : FactAttribute
{
    public NotOnWindowsFactAttribute()
    {
        if (OperatingSystem.IsWindows())
        {
            Skip = "MPRIS artwork URIs are built from Unix paths; this never runs on Windows.";
        }
    }
}
