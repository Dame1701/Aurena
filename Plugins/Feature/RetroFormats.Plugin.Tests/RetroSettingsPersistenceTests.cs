// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Testing;
using Microsoft.Extensions.DependencyInjection;
using RetroFormats.Plugin.Events;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Tests;

// The Retro settings must persist to their appsettings.json section on change. Drives the real mapping the
// plugin registers, built from a settings snapshot so a dropped field would surface here.
public sealed class RetroSettingsPersistenceTests
{
    [Fact]
    public void SettingsEvent_WritesFieldsToTheRetroSection()
    {
        var services = new ServiceCollection();
        services.AddSettingsServices();
        var probe = SettingsPersistenceProbe.From(services);

        var settings = new RetroFormatsSettings
        {
            SidModel = "Mos8580",
            StereoSeparation = 40,
            HvscPath = "/music/C64Music",
            AyVolume = 120,
            DefaultAyLengthSeconds = 240,
            DefaultAsapLengthSeconds = 300
        };

        var (section, json) = probe.Apply(RetroSettingsChangedEvent.From(settings));

        Assert.Equal(RetroFormatsSettings.SectionName, section);
        Assert.Equal("Mos8580", (string)json["SidModel"]!);
        Assert.Equal(40, (int)json["StereoSeparation"]!);
        Assert.Equal("/music/C64Music", (string)json["HvscPath"]!);
        Assert.Equal(120, (int)json["AyVolume"]!);
        Assert.Equal(240, (int)json["DefaultAyLengthSeconds"]!);
        // The Atari/POKEY default was bound by the editor but never mapped here, so changing it was lost on
        // restart — the field simply never reached the section.
        Assert.Equal(300, (int)json["DefaultAsapLengthSeconds"]!);
    }
}