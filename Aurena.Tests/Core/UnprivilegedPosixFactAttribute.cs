// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Tests.Core;

/// <summary>
///     A <see cref="FactAttribute" /> that reports the test as <em>skipped</em> unless the run is on a POSIX
///     platform as an unprivileged user — for tests that assert something is refused by the permission bits.
///     Root bypasses those bits entirely, so such a test would quietly invert into a false pass.
///     <para>
///         Skipping rather than returning early follows <c>DiscRequiredFactAttribute</c>: a test that could not
///         run must never be counted as one that passed.
///     </para>
/// </summary>
public sealed class UnprivilegedPosixFactAttribute : FactAttribute
{
    public UnprivilegedPosixFactAttribute()
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
        {
            Skip = "POSIX permission bits only";
        }
        else if (Environment.IsPrivilegedProcess)
        {
            Skip = "a privileged process bypasses the permission bits under test";
        }
    }
}