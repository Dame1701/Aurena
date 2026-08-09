// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Testing;
using Microsoft.Extensions.DependencyInjection;
using Subsonic.Plugin.Events;

namespace Subsonic.Plugin.Tests;

// The Subsonic server settings must persist to their appsettings.json section on change. Drives the real
// mapping the plugin registers, so a wrong or missing key fails here.
public sealed class SubsonicSettingsPersistenceTests
{
    [Fact]
    public void ServerSettingsEvent_WritesEveryFieldToTheSubsonicSection()
    {
        var services = new ServiceCollection();
        services.AddSubsonicServer();
        var probe = SettingsPersistenceProbe.From(services);

        var profileId = Guid.NewGuid();
        var (section, json) = probe.Apply(new SubsonicServerSettingsChangedEvent(
            Enabled: true, 4533, "user", "pass", "api-key", profileId));

        Assert.Equal(SubsonicSettings.SectionName, section);
        Assert.True((bool)json["Enabled"]!);
        Assert.Equal(4533, (int)json["Port"]!);
        Assert.Equal("user", (string)json["Username"]!);
        Assert.Equal("pass", (string)json["Password"]!);
        Assert.Equal("api-key", (string)json["ApiKey"]!);
        Assert.Equal(profileId, json["StreamingProfileId"]!.GetValue<Guid>());
    }
}
