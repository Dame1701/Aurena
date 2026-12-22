// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Events;

internal sealed record RetroSettingsChangedEvent(
    string CiaModel,
    string ClockSpeed,
    string ClockSpeedOption,
    string SidModel,
    string SidModelOption,
    bool FilterEnabled,
    bool DigiBoostEnabled,
    string Mixer,
    int StereoSeparation,
    string HvscPath,
    string LastScannedHvscPath,
    bool StilEnabled,
    bool BugListEnabled,
    bool SongLengthEnabled,
    int MinSubsongDurationSeconds,
    bool UseMachineArtwork,
    int AyVolume,
    int BeeperVolume,
    int AyStereoSeparation,
    int DefaultAyLengthSeconds,
    int LastScannedDefaultAyLengthSeconds,
    int DefaultAsapLengthSeconds,
    int LastScannedDefaultAsapLengthSeconds) : AppEvent, IDomainEvent
{
    // Snapshots the current settings singleton into the change notification. The single place the full
    // field set is mapped, shared by the settings editor and the scan-time HVSC auto-detect.
    public static RetroSettingsChangedEvent From(RetroFormatsSettings s) => new(
        s.CiaModel,
        s.ClockSpeed,
        s.ClockSpeedOption,
        s.SidModel,
        s.SidModelOption,
        s.FilterEnabled,
        s.DigiBoostEnabled,
        s.Mixer,
        s.StereoSeparation,
        s.HvscPath,
        s.LastScannedHvscPath,
        s.StilEnabled,
        s.BugListEnabled,
        s.SongLengthEnabled,
        s.MinSubsongDurationSeconds,
        s.UseMachineArtwork,
        s.AyVolume,
        s.BeeperVolume,
        s.AyStereoSeparation,
        s.DefaultAyLengthSeconds,
        s.LastScannedDefaultAyLengthSeconds,
        s.DefaultAsapLengthSeconds,
        s.LastScannedDefaultAsapLengthSeconds);
}