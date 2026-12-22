// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Xunit;

namespace Asap.Tests;

// This WAV-dump test is a dev-box listening aid: it writes .wav files under ~/Music/Sap-wav and, when present,
// sweeps a large personal SAP library there. It has no CI value and writes outside the workspace, so gate it
// behind an explicit opt-in env var — mirroring AURENA_DISC_TESTS / AURENA_AY_CORPUS — and report a real skip
// rather than a body that silently no-ops (or, on a self-hosted macOS agent, throws when ~/Music is denied).
//   AURENA_ASAP_CORPUS=1 dotnet test --filter AsapWavDumpTests -l "console;verbosity=detailed"

/// <summary>
///     A <see cref="FactAttribute" /> that reports the test as <em>skipped</em> unless
///     <c>AURENA_ASAP_CORPUS=1</c> is set — for the opt-in SAP WAV-dump / local-library sweep.
/// </summary>
public sealed class CorpusRequiredFactAttribute : FactAttribute
{
    public CorpusRequiredFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("AURENA_ASAP_CORPUS") != "1")
        {
            Skip = "opt-in local SAP WAV-dump / corpus sweep — set AURENA_ASAP_CORPUS=1 to run";
        }
    }
}