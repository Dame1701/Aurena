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

    // AY (.ay Spectrum/CPC) mix, as percentages. Independent beeper/AY levels because the Spectrum's fixed
    // balance between the two was a known hardware weakness; stereo separation spreads the AY's ABC channels
    // (0 = mono, as the real Spectrum was; 100 = full).
    public int AyVolume { get; set; } = 100;
    public int BeeperVolume { get; set; } = 100;
    public int AyStereoSeparation { get; set; } = 100;

    // Fallback play time (seconds) for .ay songs that declare no length. Chiptunes loop forever, so a tune
    // with no length metadata has no intrinsic duration; this is how long to play it before auto-advancing.
    // Applied to the stored duration at scan time, so changing it wants a rescan to refresh the library.
    public int DefaultAyLengthSeconds { get; set; } = 180;

    // Same fallback for Atari 8-bit POKEY tunes (SAP and the native composer formats) that declare no length.
    public int DefaultAsapLengthSeconds { get; set; } = 180;
}