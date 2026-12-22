// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Encoding;

namespace AudioTransformation.Plugin.Data.Models;

internal class EncodingProfile
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public EncodingFormat Format { get; set; }
    public string Data { get; set; } = string.Empty;
}