// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Xunit;

namespace Ay.Tests;

// The AY corpus tests sweep a large personal library under ~/Music/AY that only exists on a dev box. They used
// to gate on Directory.Exists, but that is not enough on a self-hosted macOS CI agent running as the same user:
// the folder *exists* (so the guard passed) yet the sandboxed agent process is denied read access by macOS
// privacy protection, so the enumeration threw and the run failed. Gate on an explicit opt-in env var instead,
// mirroring AURENA_DISC_TESTS — and report a real skip, not an early-return that masquerades as a pass.
//   AURENA_AY_CORPUS=1 dotnet test --filter AyModuleLoaderTests -l "console;verbosity=detailed"

/// <summary>
///     A <see cref="FactAttribute" /> that reports the test as <em>skipped</em> unless
///     <c>AURENA_AY_CORPUS=1</c> is set — for the opt-in sweeps over the full local AY library.
/// </summary>
public sealed class CorpusRequiredFactAttribute : FactAttribute
{
    public CorpusRequiredFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("AURENA_AY_CORPUS") != "1")
        {
            Skip = "opt-in local AY-corpus sweep — set AURENA_AY_CORPUS=1 to run";
        }
    }
}

/// <summary>
///     The <see cref="TheoryAttribute" /> counterpart of <see cref="CorpusRequiredFactAttribute" />.
/// </summary>
public sealed class CorpusRequiredTheoryAttribute : TheoryAttribute
{
    public CorpusRequiredTheoryAttribute()
    {
        if (Environment.GetEnvironmentVariable("AURENA_AY_CORPUS") != "1")
        {
            Skip = "opt-in local AY-corpus sweep — set AURENA_AY_CORPUS=1 to run";
        }
    }
}