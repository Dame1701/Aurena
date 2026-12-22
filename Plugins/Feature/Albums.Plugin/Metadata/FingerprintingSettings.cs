// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Metadata;

internal class FingerprintingSettings
{
    public const string SectionName = "Album.Plugin:Fingerprinting";

    // Optional explicit path to the fpcalc executable. Empty (the default — not written to the shipped
    // appsettings.json) means auto-resolve: PATH, plus known install locations for GUI launches that
    // don't inherit the shell PATH. Set this in the shared appsettings.json only when fpcalc lives
    // somewhere non-standard. See FpcalcService.ResolveFpcalcPath and INSTALL.md.
    public string FpcalcPath { get; set; } = string.Empty;
}