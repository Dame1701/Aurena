// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Events;
using Aurena.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Albums.Plugin.Tests;

// The AcoustID media-scan settings persist to their nested appsettings.json section on change, including
// the API key: it is a bundled application key (shared, low-value quota), not a per-user secret, so it is
// kept in JSON rather than the OS credential store.
public sealed class AcoustIdSettingsPersistenceTests
{
    private static readonly AcoustIdSettingsChangedEvent SampleEvent = new("abc123", 0.8);

    [Fact]
    public void SettingsEvent_WritesTheApiKeyAndConfidenceToTheAcoustIdSection()
    {
        var services = new ServiceCollection();
        new RegisterPlugin().RegisterServices(services);
        var probe = SettingsPersistenceProbe.From(services);

        var (section, json) = probe.Apply(SampleEvent);

        Assert.Equal("Album.Plugin:AcoustId", section);
        Assert.Equal("abc123", (string)json["ApiKey"]!);
        Assert.Equal(0.8, (double)json["MinimumConfidence"]!);
    }

    [Fact]
    public void SettingsEvent_DoesNotRouteTheApiKeyToTheCredentialStore()
    {
        var services = new ServiceCollection();
        new RegisterPlugin().RegisterServices(services);
        var probe = SecretPersistenceProbe.From(services);

        // The AcoustID key is no longer a secret, so no extractor routes it to the credential store.
        Assert.Throws<InvalidOperationException>(() => probe.Apply(SampleEvent));
    }
}