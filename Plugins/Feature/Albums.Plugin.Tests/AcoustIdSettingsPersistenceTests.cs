// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Events;
using Aurena.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Albums.Plugin.Tests;

// The AcoustID media-scan settings must persist to their nested appsettings.json section on change. Drives
// the real mapping the plugin registers.
public sealed class AcoustIdSettingsPersistenceTests
{
    [Fact]
    public void SettingsEvent_WritesKeyAndConfidenceToTheAcoustIdSection()
    {
        var services = new ServiceCollection();
        new RegisterPlugin().RegisterServices(services);
        var probe = SettingsPersistenceProbe.From(services);

        var (section, json) = probe.Apply(new MediaScanSettingsChangedEvent("abc123", 0.8));

        Assert.Equal("Album.Plugin:AcoustId", section);
        Assert.Equal("abc123", (string)json["ApiKey"]!);
        Assert.Equal(0.8, (double)json["MinimumConfidence"]!);
    }
}
