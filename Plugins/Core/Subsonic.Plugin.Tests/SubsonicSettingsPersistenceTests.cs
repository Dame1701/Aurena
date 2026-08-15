// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Testing;
using Microsoft.Extensions.DependencyInjection;
using Subsonic.Plugin.Events;

namespace Subsonic.Plugin.Tests;

// The Subsonic server settings persist to their appsettings.json section on change — except the password
// and API key, which are secrets: they go to the OS credential store, never the JSON.
public sealed class SubsonicSettingsPersistenceTests
{
    private static SubsonicServerSettingsChangedEvent SampleEvent(Guid profileId)
        => new(true, 4533, "user", "pass", "api-key", profileId);

    [Fact]
    public void ServerSettingsEvent_WritesNonSecretFieldsToTheSubsonicSection()
    {
        var services = new ServiceCollection();
        services.AddSubsonicServer();
        var probe = SettingsPersistenceProbe.From(services);

        var profileId = Guid.NewGuid();
        var (section, json) = probe.Apply(SampleEvent(profileId));

        Assert.Equal(SubsonicSettings.SectionName, section);
        Assert.True((bool)json["Enabled"]!);
        Assert.Equal(4533, (int)json["Port"]!);
        Assert.Equal("user", (string)json["Username"]!);
        Assert.Equal(profileId, json["StreamingProfileId"]!.GetValue<Guid>());
    }

    [Fact]
    public void ServerSettingsEvent_KeepsPasswordAndApiKeyOutOfTheJson()
    {
        var services = new ServiceCollection();
        services.AddSubsonicServer();
        var probe = SettingsPersistenceProbe.From(services);

        var (_, json) = probe.Apply(SampleEvent(Guid.NewGuid()));

        Assert.False(json.ContainsKey("Password"));
        Assert.False(json.ContainsKey("ApiKey"));
    }

    [Fact]
    public void ServerSettingsEvent_RoutesPasswordAndApiKeyToTheCredentialStore()
    {
        var services = new ServiceCollection();
        services.AddSubsonicServer();
        var probe = SecretPersistenceProbe.From(services);

        var secrets = probe.Apply(SampleEvent(Guid.NewGuid()));

        Assert.Contains((SubsonicSecretKeys.Password, "pass"), secrets);
        Assert.Contains((SubsonicSecretKeys.ApiKey, "api-key"), secrets);
    }
}