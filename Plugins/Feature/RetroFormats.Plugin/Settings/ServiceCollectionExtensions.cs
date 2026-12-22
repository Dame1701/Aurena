// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MessageBus;
using Aurena.Infrastructure.Services;
using Aurena.UI.Editors;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using RetroFormats.Plugin.Events;

namespace RetroFormats.Plugin.Settings;

internal static class ServiceCollectionExtensions
{
    public static void AddSettingsServices(this IServiceCollection services)
    {
        services.AddPluginSettings<RetroFormatsSettings>(RetroFormatsSettings.SectionName);
        services.AddSettingsPersistence<RetroSettingsChangedEvent>(RetroFormatsSettings.SectionName, (e, s) =>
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
            s["LastScannedHvscPath"] = e.LastScannedHvscPath;
            s["StilEnabled"] = e.StilEnabled;
            s["BugListEnabled"] = e.BugListEnabled;
            s["SongLengthEnabled"] = e.SongLengthEnabled;
            s["MinSubsongDurationSeconds"] = e.MinSubsongDurationSeconds;
            s["UseMachineArtwork"] = e.UseMachineArtwork;
            s["AyVolume"] = e.AyVolume;
            s["BeeperVolume"] = e.BeeperVolume;
            s["AyStereoSeparation"] = e.AyStereoSeparation;
            s["DefaultAyLengthSeconds"] = e.DefaultAyLengthSeconds;
            s["LastScannedDefaultAyLengthSeconds"] = e.LastScannedDefaultAyLengthSeconds;
            s["DefaultAsapLengthSeconds"] = e.DefaultAsapLengthSeconds;
            s["LastScannedDefaultAsapLengthSeconds"] = e.LastScannedDefaultAsapLengthSeconds;
        });

        services.AddSingleton<RetroSettingsEditorViewModel>(sp =>
            new RetroSettingsEditorViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<RetroFormatsSettings>(),
                sp.GetRequiredService<IDispatcher>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<RetroSettingsEditorViewModel>());
    }
}