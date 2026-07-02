// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;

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
    bool StilEnabled,
    bool BugListEnabled,
    bool SongLengthEnabled,
    int MinSubsongDurationSeconds,
    int AyVolume,
    int BeeperVolume,
    int AyStereoSeparation,
    int DefaultAyLengthSeconds) : AppEvent, IDomainEvent;