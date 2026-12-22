// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Nodes;
using Aurena.Core.Security;
using Aurena.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Podcast.Plugin.Settings;

namespace Podcast.Plugin.Tests;

// The Podcast settings persist to their appsettings.json section on change — except the PodcastIndex API
// credentials, which are secrets: they go to the OS credential store and must never be written to the JSON.
public sealed class PodcastSettingsPersistenceTests
{
    private static readonly PodcastSettingsChangedEvent SampleEvent =
        new("key", "secret", 30, "pool-id", true);

    [Fact]
    public void SettingsEvent_WritesNonSecretFieldsToThePodcastSection()
    {
        var services = new ServiceCollection();
        services.AddPodcastSettings();
        var probe = SettingsPersistenceProbe.From(services);

        var (section, json) = probe.Apply(SampleEvent);

        Assert.Equal(PodcastSettings.SectionName, section);
        Assert.Equal(30, (int)json["RefreshIntervalMinutes"]!);
        Assert.Equal("pool-id", (string)json["DefaultMediaPoolId"]!);
        Assert.True((bool)json["AutoDownload"]!);
    }

    // Builds before the OS credential store existed wrote these straight into the section as plaintext.
    // Declining to write the key is not enough to remove one already on disk — the real service mutates
    // the section it loaded — so the save that migrates them into the store must scrub the old copy.
    [Fact]
    public void SettingsEvent_ScrubsPlaintextApiCredentialsLeftByAnOlderBuild()
    {
        var services = new ServiceCollection();
        services.AddPodcastSettings();
        var probe = SettingsPersistenceProbe.From(services);

        var existing = new JsonObject
        {
            ["ApiKey"] = "plaintext-key",
            ["ApiSecret"] = "plaintext-secret"
        };

        var (_, json) = probe.Apply(SampleEvent, existing);

        Assert.False(json.ContainsKey("ApiKey"));
        Assert.False(json.ContainsKey("ApiSecret"));
    }

    [Fact]
    public void SettingsEvent_KeepsApiCredentialsOutOfTheJson()
    {
        var services = new ServiceCollection();
        services.AddPodcastSettings();
        var probe = SettingsPersistenceProbe.From(services);

        var (_, json) = probe.Apply(SampleEvent);

        Assert.False(json.ContainsKey("ApiKey"));
        Assert.False(json.ContainsKey("ApiSecret"));
    }

    [Fact]
    public void SettingsEvent_RoutesApiCredentialsToTheCredentialStore()
    {
        var services = new ServiceCollection();
        services.AddPodcastSettings();
        var probe = SecretPersistenceProbe.From(services);

        var secrets = probe.Apply(SampleEvent);

        Assert.Contains((PodcastSecretKeys.ApiKey, "key"), secrets);
        Assert.Contains((PodcastSecretKeys.ApiSecret, "secret"), secrets);
    }

    [Fact]
    public void Settings_AreHydratedFromTheCredentialStore()
    {
        var store = new FakeSecretStore();
        store.Set(PodcastSecretKeys.ApiKey, "stored-key");
        store.Set(PodcastSecretKeys.ApiSecret, "stored-secret");

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddSingleton<ISecretStore>(store);
        services.AddPodcastSettings();

        var settings = services.BuildServiceProvider().GetRequiredService<PodcastSettings>();

        Assert.Equal("stored-key", settings.ApiKey);
        Assert.Equal("stored-secret", settings.ApiSecret);
    }

    private sealed class FakeSecretStore : ISecretStore
    {
        private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

        public string? Get(string key) => _values.TryGetValue(key, out var value) ? value : null;

        public void Set(string key, string? value)
        {
            if (string.IsNullOrEmpty(value))
            {
                Delete(key);
                return;
            }

            _values[key] = value;
        }

        public void Delete(string key) => _values.Remove(key);
    }
}