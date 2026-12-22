// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Metadata;

internal class AcoustIdSettings
{
    public const string SectionName = "Album.Plugin:AcoustId";

    public string ApiKey { get; set; } = string.Empty;
    public double MinimumConfidence { get; set; } = 0.8;
}