// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace RetroFormats.Plugin.Settings;

internal class RetroFormatsSettings
{
    public const string SectionName = "RetroFormats.Plugin";

    public string CiaModel { get; set; } = "Mos6526";
    public string ClockSpeed { get; set; } = "Pal";
    public string ClockSpeedOption { get; set; } = "NotKnown";
    public string SidModel { get; set; } = "Mos6581";
    public string SidModelOption { get; set; } = "NotKnown";
    public bool FilterEnabled { get; set; } = true;
    public bool DigiBoostEnabled { get; set; } = false;
    public string Mixer { get; set; } = "ResampleInterpolate";
    public int StereoSeparation { get; set; } = 75;
    public string HvscPath { get; set; } = string.Empty;
    public bool StilEnabled { get; set; } = true;
    public bool BugListEnabled { get; set; } = true;
    public bool SongLengthEnabled { get; set; } = true;
    public int MinSubsongDurationSeconds { get; set; } = 30;
}