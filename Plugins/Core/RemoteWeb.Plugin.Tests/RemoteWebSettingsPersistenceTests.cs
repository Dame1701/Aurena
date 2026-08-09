// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Testing;
using Microsoft.Extensions.DependencyInjection;
using RemoteWeb.Plugin.Events;

namespace RemoteWeb.Plugin.Tests;

// The Remote Web settings must persist to their appsettings.json section on change. Drives the real mapping
// the plugin registers, including its optional certificate keys.
public sealed class RemoteWebSettingsPersistenceTests
{
    private static SettingsPersistenceProbe Probe()
    {
        var services = new ServiceCollection();
        services.AddRemoteWeb();
        return SettingsPersistenceProbe.From(services);
    }

    [Fact]
    public void SettingsEvent_WritesCoreFieldsAndCertificatePathsWhenSet()
    {
        var (section, json) = Probe().Apply(new RemoteWebSettingsChangedEvent(
            Enabled: true, 5544, HttpsEnabled: true, "/certs/aurena-server.pfx", "secret"));

        Assert.Equal(RemoteWebSettings.SectionName, section);
        Assert.True((bool)json["Enabled"]!);
        Assert.Equal(5544, (int)json["Port"]!);
        Assert.True((bool)json["HttpsEnabled"]!);
        Assert.Equal("/certs/aurena-server.pfx", (string)json["CertificatePath"]!);
        Assert.Equal("secret", (string)json["CertificatePassword"]!);
    }

    [Fact]
    public void SettingsEvent_OmitsCertificateKeysWhenNull()
    {
        var (_, json) = Probe().Apply(new RemoteWebSettingsChangedEvent(Enabled: false, 5544));

        Assert.False(json.ContainsKey("CertificatePath"));
        Assert.False(json.ContainsKey("CertificatePassword"));
    }
}
