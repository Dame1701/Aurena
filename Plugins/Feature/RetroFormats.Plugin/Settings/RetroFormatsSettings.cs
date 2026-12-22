// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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

    // The HVSC the last completed scan actually read song lengths from. Scan bookkeeping rather than a user
    // choice: comparing it against HvscPath is how a scan knows the SID durations it holds are stale and must
    // be re-read (see SidSignatureRefresh). Recorded only on a completed run, so a cancelled scan re-reads.
    public string LastScannedHvscPath { get; set; } = string.Empty;
    public bool StilEnabled { get; set; } = true;
    public bool BugListEnabled { get; set; } = true;
    public bool SongLengthEnabled { get; set; } = true;
    public int MinSubsongDurationSeconds { get; set; } = 30;

    // Collection grid tiles: false shows the generic retro icon (the default, what shipped before);
    // true replaces it with artwork of the machine(s) the collection targets, tiled when it spans more
    // than one. Off by default so existing libraries look unchanged until the user opts in.
    public bool UseMachineArtwork { get; set; }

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

    // The default length the last completed scan actually applied. Scan bookkeeping, like LastScannedHvscPath:
    // comparing it against DefaultAyLengthSeconds is how a scan knows the .ay durations it holds are stale.
    // Deliberately not defaulted to 180 — a library scanned before this existed was read against an unknown
    // value, so the first scan after upgrading re-reads the .ay modules once and settles it.
    public int LastScannedDefaultAyLengthSeconds { get; set; }

    // Same fallback for Atari 8-bit POKEY tunes (SAP and the native composer formats) that declare no length.
    public int DefaultAsapLengthSeconds { get; set; } = 180;

    // As LastScannedDefaultAyLengthSeconds, for the POKEY formats.
    public int LastScannedDefaultAsapLengthSeconds { get; set; }
}