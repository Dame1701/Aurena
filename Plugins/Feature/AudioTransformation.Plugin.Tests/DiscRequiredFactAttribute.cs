// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.Tests;

/// <summary>
///     A <see cref="FactAttribute" /> that reports the test as <em>skipped</em> unless <c>AURENA_DISC_TESTS=1</c>
///     is set — for tests needing a real optical drive with an audio CD loaded. Skipping (rather than an early
///     return) keeps the run honest: a test that cannot run is never reported as one that passed.
/// </summary>
public sealed class DiscRequiredFactAttribute : FactAttribute
{
    public DiscRequiredFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("AURENA_DISC_TESTS") != "1")
        {
            Skip = "requires a loaded audio CD — set AURENA_DISC_TESTS=1 to run";
        }
    }
}