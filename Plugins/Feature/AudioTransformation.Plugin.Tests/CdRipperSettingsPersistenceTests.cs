// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.CdRipper;
using AudioTransformation.Plugin.Events;
using Aurena.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AudioTransformation.Plugin.Tests;

// The CD Ripper settings must persist to their appsettings.json section on change. Drives the real mapping
// the plugin registers (the paranoia mode is stored by name).
public sealed class CdRipperSettingsPersistenceTests
{
    [LinuxOnlyFact]
    public void SettingsEvent_WritesDeviceAndParanoiaMode()
    {
        var services = new ServiceCollection();
        services.AddCdRipperServices();
        var probe = SettingsPersistenceProbe.From(services);

        var (section, json) = probe.Apply(new CdRipperSettingsChangedEvent("/dev/sr0", ParanoiaMode.None));

        Assert.Equal(CdRipperSettings.SectionName, section);
        Assert.Equal("/dev/sr0", (string)json["Device"]!);
        Assert.Equal("None", (string)json["ParanoiaMode"]!);
    }
}