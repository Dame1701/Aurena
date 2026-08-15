// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Events;
using Albums.Plugin.Metadata;
using Aurena.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Albums.Plugin.Tests;

// The AcoustID media-scan settings persist to their nested appsettings.json section on change — except the
// API key, which is a secret: it goes to the OS credential store, never the JSON.
public sealed class AcoustIdSettingsPersistenceTests
{
    private static readonly MediaScanSettingsChangedEvent SampleEvent = new("abc123", 0.8);

    [Fact]
    public void SettingsEvent_WritesConfidenceToTheAcoustIdSection_WithoutTheApiKey()
    {
        var services = new ServiceCollection();
        new RegisterPlugin().RegisterServices(services);
        var probe = SettingsPersistenceProbe.From(services);

        var (section, json) = probe.Apply(SampleEvent);

        Assert.Equal("Album.Plugin:AcoustId", section);
        Assert.Equal(0.8, (double)json["MinimumConfidence"]!);
        Assert.False(json.ContainsKey("ApiKey"));
    }

    [Fact]
    public void SettingsEvent_RoutesTheApiKeyToTheCredentialStore()
    {
        var services = new ServiceCollection();
        new RegisterPlugin().RegisterServices(services);
        var probe = SecretPersistenceProbe.From(services);

        var secrets = probe.Apply(SampleEvent);

        Assert.Contains((AcoustIdSecretKeys.ApiKey, "abc123"), secrets);
    }
}