// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Nodes;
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

    // Builds before the OS credential store existed wrote the password and API key straight into this
    // section as plaintext. Hydration still reads them (store value ?? JSON value), so an upgrade keeps
    // working — but the save that moves them into the store has to take the plaintext copy with it.
    // Merely declining to write the key leaves whatever is already on disk untouched: the real service
    // mutates the section it loaded, so a stale secret survives every later save.
    [Fact]
    public void ServerSettingsEvent_ScrubsAPlaintextPasswordAndApiKeyLeftByAnOlderBuild()
    {
        var services = new ServiceCollection();
        services.AddSubsonicServer();
        var probe = SettingsPersistenceProbe.From(services);

        var existing = new JsonObject
        {
            ["Password"] = "plaintext-from-an-older-build",
            ["ApiKey"] = "plaintext-api-key"
        };

        var (_, json) = probe.Apply(SampleEvent(Guid.NewGuid()), existing);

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