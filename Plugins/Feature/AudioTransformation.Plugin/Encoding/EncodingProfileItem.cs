// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.Encoding;

internal class EncodingProfileItem
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public EncodingFormat Format { get; set; }
    public string Data { get; set; } = string.Empty;

    // How the format reads in a picker — "AAC", not the enum's "Aac". Uppercasing matches every format
    // descriptor's own DisplayName today, and stays right for an acronym-shaped format added later; a
    // descriptor whose label is genuinely mixed-case would want plumbing through instead.
    public string FormatLabel => Format.ToString().ToUpperInvariant();
}