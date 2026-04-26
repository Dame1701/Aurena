// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Tagger.Plugin.Settings;

public class TaggerSettings
{
    public const string SectionName = "Tagger";

    public string AcoustIdApiKey { get; set; } = string.Empty;
    public string MusicBrainzUserAgent { get; set; } = "Audora/1.0 (github.com/AudoraMusic/Audora)";
    public double MinimumConfidence { get; set; } = 0.8;
    public int ScanParallelism { get; set; } = 4;
    public bool OverwriteTitle { get; set; } = true;
    public bool OverwriteArtist { get; set; } = true;
    public bool OverwriteAlbum { get; set; } = true;
    public bool OverwriteYear { get; set; } = true;
    public bool OverwriteTrackNumber { get; set; } = true;
}
