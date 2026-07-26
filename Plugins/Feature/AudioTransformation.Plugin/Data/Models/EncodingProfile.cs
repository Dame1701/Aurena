// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using AudioTransformation.Plugin.Encoding;

namespace AudioTransformation.Plugin.Data.Models;

internal class EncodingProfile
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public EncodingFormat Format { get; set; }
    public string Data { get; set; } = string.Empty;
}