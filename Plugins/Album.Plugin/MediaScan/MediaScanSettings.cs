// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Album.Plugin.MediaScan;

public class MediaScanSettings
{
    public const string SectionName = "MediaScan";

    public string AcoustIdApiKey { get; set; } = string.Empty;
    public double MinimumConfidence { get; set; } = 0.8;
    public int ScanParallelism { get; set; } = 4;
    public bool UseMusicBrainz { get; set; } = true;
}