// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Testing;
using Jukebox.Plugin.Events;
using Jukebox.Plugin.Jukebox;
using Microsoft.Extensions.DependencyInjection;

namespace Jukebox.Plugin.Tests;

// The Jukebox settings must persist to their appsettings.json section on change. Drives the real mapping the
// plugin registers.
public sealed class JukeboxSettingsPersistenceTests
{
    [Fact]
    public void SettingsEvent_WritesCooldownFields()
    {
        var services = new ServiceCollection();
        services.AddJukeboxServices();
        var probe = SettingsPersistenceProbe.From(services);

        var (section, json) = probe.Apply(new JukeboxSettingsChangedEvent(true, 90));

        Assert.Equal(JukeboxSettings.SectionName, section);
        Assert.True((bool)json["CooldownEnabled"]!);
        Assert.Equal(90, (int)json["CooldownDurationSeconds"]!);
    }
}