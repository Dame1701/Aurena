// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace RetroFormats.Plugin.Tests;

/// <summary>
///     A <see cref="FactAttribute" /> that reports the test as <em>skipped</em> unless <c>AURENA_RETRO_FIXTURE</c>
///     points at a real retro tune (a <c>.sid</c>, <c>.mod</c>, …) — for tests that render actual audio through
///     the vendored NostalgicPlayer. Skipping (rather than an early return) keeps the run honest: a test that
///     cannot run is never reported as one that passed. Mirrors <c>DiscRequiredFactAttribute</c>.
/// </summary>
public sealed class RetroFixtureRequiredFactAttribute : FactAttribute
{
    public RetroFixtureRequiredFactAttribute()
    {
        if (FixturePath is null)
        {
            Skip = "requires a real retro tune — set AURENA_RETRO_FIXTURE to its path to run";
        }
    }

    /// <summary>The fixture tune's path, or <c>null</c> when the variable is unset or names a missing file.</summary>
    public static string? FixturePath
    {
        get
        {
            var path = Environment.GetEnvironmentVariable("AURENA_RETRO_FIXTURE");
            return !string.IsNullOrWhiteSpace(path) && File.Exists(path) ? path : null;
        }
    }
}