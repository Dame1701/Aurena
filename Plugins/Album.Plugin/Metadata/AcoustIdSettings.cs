// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Album.Plugin.Metadata;

public class AcoustIdSettings
{
    public const string SectionName = "Album.Plugin:AcoustId";

    public string ApiKey { get; set; } = string.Empty;
    public double MinimumConfidence { get; set; } = 0.8;
}