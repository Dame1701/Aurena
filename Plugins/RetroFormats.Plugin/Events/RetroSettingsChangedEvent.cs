// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using MessagePack;

namespace RetroFormats.Plugin.Events;

[MessagePackObject(true)]
public sealed record RetroSettingsChangedEvent(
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
    int MinSubsongDurationSeconds) : AppEvent;