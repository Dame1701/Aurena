// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Infrastructure.Services;
using RetroFormats.Plugin.Events;

namespace RetroFormats.Plugin.Settings;

public class RetroPluginSettingsContributor : ISettingsPersistenceContributor
{
    public void Configure(ISettingsPersistenceService persistence)
    {
        persistence.Register<RetroSettingsChangedEvent>("RetroFormats.Plugin", (e, s) =>
        {
            s["CiaModel"] = e.CiaModel;
            s["ClockSpeed"] = e.ClockSpeed;
            s["ClockSpeedOption"] = e.ClockSpeedOption;
            s["SidModel"] = e.SidModel;
            s["SidModelOption"] = e.SidModelOption;
            s["FilterEnabled"] = e.FilterEnabled;
            s["DigiBoostEnabled"] = e.DigiBoostEnabled;
            s["Mixer"] = e.Mixer;
            s["StereoSeparation"] = e.StereoSeparation;
            s["HvscPath"] = e.HvscPath;
            s["StilEnabled"] = e.StilEnabled;
            s["BugListEnabled"] = e.BugListEnabled;
            s["SongLengthEnabled"] = e.SongLengthEnabled;
        });
    }
}