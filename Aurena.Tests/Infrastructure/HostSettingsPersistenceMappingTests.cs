// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Hosts.Workflows;
using Aurena.OsIntegration;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Tests.Infrastructure;

// The host-owned sections that persist through a contributor (rather than a built-in registration): their
// settings-changed event must write the right keys into the right appsettings.json section. Drives the REAL
// mapping the host registers via AddViewModels, so a wrong key would fail here — the layer a view-model
// "published the event" test can't see.
public sealed class HostSettingsPersistenceMappingTests
{
    private static SettingsPersistenceProbe Probe()
    {
        var services = new ServiceCollection();
        services.AddViewModels();
        return SettingsPersistenceProbe.From(services);
    }

    [Fact]
    public void MediaScanEvent_WritesModeAndManualCount()
    {
        var (section, json) = Probe().Apply(
            new MediaScanSettingsChangedEvent(MediaScanConcurrencyMode.Manual, 6));

        Assert.Equal(MediaScanSettings.SectionName, section);
        Assert.Equal("Manual", (string)json["ConcurrencyMode"]!);
        Assert.Equal(6, (int)json["ManualConcurrency"]!);
    }

    [Fact]
    public void WorkflowsEvent_WritesMaxRecent()
    {
        var (section, json) = Probe().Apply(new WorkflowsSettingsChangedEvent(75));

        Assert.Equal(WorkflowsSettings.SectionName, section);
        Assert.Equal(75, (int)json["MaxRecent"]!);
    }

    [Fact]
    public void BackupEvent_WritesScheduleKeys()
    {
        var (section, json) = Probe().Apply(new BackupSettingsChangedEvent(true, 14, 5));

        Assert.Equal(BackupSettings.SectionName, section);
        Assert.True((bool)json["AutomaticBackupsEnabled"]!);
        Assert.Equal(14, (int)json["FrequencyDays"]!);
        Assert.Equal(5, (int)json["RetentionCount"]!);
    }

    [Fact]
    public void OsIntegrationEvent_WritesAllThreeSwitches()
    {
        var (section, json) = Probe().Apply(
            new OsIntegrationSettingsChangedEvent(true, false, true));

        Assert.Equal(OsIntegrationSettings.SectionName, section);
        Assert.True((bool)json["ShowNowPlaying"]!);
        Assert.False((bool)json["RespondToMediaKeys"]!);
        Assert.True((bool)json["PreventSleep"]!);
    }

    [Fact]
    public void OnboardingEvent_WritesCompletedFlag()
    {
        var (section, json) = Probe().Apply(new OnboardingSettingsChangedEvent(true));

        Assert.Equal(OnboardingSettings.SectionName, section);
        Assert.True((bool)json["Completed"]!);
    }
}