// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Metadata;

/// <summary>
///     There is no fpcalc to run (Chromaprint is not installed, or not where it was looked for). Distinct from
///     fpcalc failing on one file, which is a null fingerprint.
/// </summary>
internal sealed class FpcalcNotInstalledException(string path, Exception innerException)
    : Exception($"fpcalc was not found at '{path}'.", innerException);
