// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Testing;
using Assistant.Plugin.Events;
using Microsoft.Extensions.DependencyInjection;

namespace Assistant.Plugin.Tests;

// The Assistant settings must persist to their appsettings.json section on change. Drives the real mapping
// the plugin registers.
public sealed class AssistantSettingsPersistenceTests
{
    [Fact]
    public void SettingsEvent_WritesEveryFieldToTheAssistantSection()
    {
        var services = new ServiceCollection();
        services.AddAssistant();
        var probe = SettingsPersistenceProbe.From(services);

        var (section, json) = probe.Apply(new AssistantSettingsChangedEvent(
            Enabled: true, "http://localhost:11434", "llama3.1:8b", TrackLimit: 40, HistoryTurns: 6));

        Assert.Equal(AssistantSettings.SectionName, section);
        Assert.True((bool)json["Enabled"]!);
        Assert.Equal("http://localhost:11434", (string)json["Endpoint"]!);
        Assert.Equal("llama3.1:8b", (string)json["Model"]!);
        Assert.Equal(40, (int)json["TrackLimit"]!);
        Assert.Equal(6, (int)json["HistoryTurns"]!);
    }
}
