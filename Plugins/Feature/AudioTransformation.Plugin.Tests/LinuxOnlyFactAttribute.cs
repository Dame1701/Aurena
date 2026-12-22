// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.Tests;

/// <summary>
///     A <see cref="FactAttribute" /> that reports the test as <em>skipped</em> off Linux — for tests that drive
///     behaviour only registered on Linux, where <c>AddCdRipperServices</c> contributes the CD-rip feature
///     (elsewhere it is deliberately not contributed). Skipping (rather than an early return) keeps the run
///     honest: a test that cannot run is never reported as one that passed.
/// </summary>
public sealed class LinuxOnlyFactAttribute : FactAttribute
{
    public LinuxOnlyFactAttribute()
    {
        if (!OperatingSystem.IsLinux())
        {
            Skip = "CD-rip services are only registered on Linux";
        }
    }
}