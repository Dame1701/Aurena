// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Testing;
using Microsoft.Extensions.DependencyInjection;
using Podcast.Plugin.Settings;

namespace Podcast.Plugin.Tests;

// The Podcast settings must persist to their appsettings.json section on change. Drives the real mapping the
// plugin registers.
public sealed class PodcastSettingsPersistenceTests
{
    [Fact]
    public void SettingsEvent_WritesEveryFieldToThePodcastSection()
    {
        var services = new ServiceCollection();
        services.AddPodcastSettings();
        var probe = SettingsPersistenceProbe.From(services);

        var (section, json) = probe.Apply(new PodcastSettingsChangedEvent(
            "key", "secret", RefreshIntervalMinutes: 30, "pool-id", AutoDownload: true));

        Assert.Equal(PodcastSettings.SectionName, section);
        Assert.Equal("key", (string)json["ApiKey"]!);
        Assert.Equal("secret", (string)json["ApiSecret"]!);
        Assert.Equal(30, (int)json["RefreshIntervalMinutes"]!);
        Assert.Equal("pool-id", (string)json["DefaultMediaPoolId"]!);
        Assert.True((bool)json["AutoDownload"]!);
    }
}
