// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Nodes;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Infrastructure;

// SettingsPersistenceService listens for settings-changed events and persists each into its section of
// appsettings.json. These tests point it at a temp file (internal ctor) and assert the observable
// behaviour: after publishing an event, the on-disk JSON has the expected section/keys, untouched
// sections survive, and the public Register API supports nested ("a:b") sections.
public sealed class SettingsPersistenceServiceTests : IDisposable
{
    private readonly SyncBus _bus = new();
    private readonly string _settingsPath = Path.Combine(Path.GetTempPath(), $"aurena-settings-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        foreach (var path in new[]
                 {
                     _settingsPath,
                     _settingsPath + ".tmp"
                 }.Where(File.Exists))
        {
            File.Delete(path);
        }
    }

    private SettingsPersistenceService CreateService()
        => new(
            _bus, NullLogger<SettingsPersistenceService>.Instance, [], _settingsPath);

    private void SeedFile(string json)
    {
        File.WriteAllText(_settingsPath, json);
    }

    private JsonObject ReadFile()
        => JsonNode.Parse(File.ReadAllText(_settingsPath))!.AsObject();

    // ── Built-in registrations ───────────────────────────────────────────────────

    [Fact]
    public void CrossfadeEvent_WritesEnabledAndDurationIntoCrossfadeSection()
    {
        // Arrange
        SeedFile("{}");
        var service = CreateService();

        // Act
        _bus.Publish(new CrossfadeSettingsChangedEvent(true, 5));

        // Assert
        var crossfade = ReadFile()["Crossfade"]!.AsObject();
        Assert.True((bool)crossfade["Enabled"]!);
        Assert.Equal(5, (int)crossfade["DurationSeconds"]!);
    }

    [Fact]
    public void VolumeEvent_WritesLevelAndMute()
    {
        // Arrange
        SeedFile("{}");
        var service = CreateService();

        // Act
        _bus.Publish(new VolumeChangedEvent(0.42f, true));

        // Assert
        var volume = ReadFile()["Volume"]!.AsObject();
        Assert.Equal(0.42f, (float)volume["Level"]!, 3);
        Assert.True((bool)volume["IsMuted"]!);
    }

    [Fact]
    public void PlaybackModeEvent_WritesShuffleAndLoop()
    {
        // Arrange
        SeedFile("{}");
        var service = CreateService();

        // Act
        _bus.Publish(new PlaybackModeChangedEvent(true, LoopMode.One));

        // Assert — the loop enum is stored by name so config binding restores it.
        var mode = ReadFile()["PlaybackMode"]!.AsObject();
        Assert.True((bool)mode["Shuffle"]!);
        Assert.Equal("One", (string)mode["Loop"]!);
    }

    [Fact]
    public void VuMeterEvent_WritesBothFlags()
    {
        // Arrange
        SeedFile("{}");
        var service = CreateService();

        // Act
        _bus.Publish(new VuMeterSettingsChangedEvent(true, false));

        // Assert
        var vu = ReadFile()["VuMeter"]!.AsObject();
        Assert.True((bool)vu["PinkNoiseCorrection"]!);
        Assert.False((bool)vu["ShowEqVuMeter"]!);
    }

    [Fact]
    public void VuBarPitchEvent_WritesTheWidthIntoTheThemeSection()
    {
        // Arrange
        SeedFile("{}");
        var service = CreateService();

        // Act
        _bus.Publish(new VuBarPitchChangedEvent(9));

        // Assert
        Assert.Equal(9, (double)ReadFile()["Theme"]!.AsObject()["VuBarPitch"]!);
    }

    [Fact]
    public void VuBarPitchEvent_WithNoWidth_ClearsTheKeyRatherThanPinningTheDefault()
    {
        // Landing back on the default must leave the key absent, so the setting keeps following the
        // built-in default if that ever changes.
        SeedFile("""{"Theme": {"VuBarPitch": 9}}""");
        var service = CreateService();

        _bus.Publish(new VuBarPitchChangedEvent(null));

        Assert.False(ReadFile()["Theme"]!.AsObject().ContainsKey("VuBarPitch"));
    }

    [Fact]
    public void LoudnessEvent_WritesAllFieldsIntoLoudnessSection()
    {
        // Arrange
        SeedFile("{}");
        var service = CreateService();

        // Act
        _bus.Publish(new LoudnessSettingsChangedEvent(
            true, LoudnessGainMode.Album, -3, false, 2));

        // Assert
        var loudness = ReadFile()["Loudness"]!.AsObject();
        Assert.True((bool)loudness["Enabled"]!);
        Assert.Equal("Album", (string)loudness["Mode"]!);
        Assert.Equal(-3, (int)loudness["PreAmpDb"]!);
        Assert.False((bool)loudness["PreventClipping"]!);
        Assert.Equal(2, (int)loudness["FallbackGainDb"]!);
    }

    [Fact]
    public void AudioMuseEvent_WritesAllFieldsIntoAudioMuseSection()
    {
        // Arrange
        SeedFile("{}");
        var service = CreateService();

        // Act
        _bus.Publish(new AudioMuseSettingsChangedEvent(
            true, "http://localhost:8000", "tok", "OLLAMA", "llama3.1:8b", "http://ollama:11434"));

        // Assert
        var audioMuse = ReadFile()["AudioMuse"]!.AsObject();
        Assert.True((bool)audioMuse["Enabled"]!);
        Assert.Equal("http://localhost:8000", (string)audioMuse["Url"]!);
        Assert.Equal("tok", (string)audioMuse["ApiToken"]!);
        Assert.Equal("OLLAMA", (string)audioMuse["AiProvider"]!);
        Assert.Equal("llama3.1:8b", (string)audioMuse["AiModel"]!);
        Assert.Equal("http://ollama:11434", (string)audioMuse["OllamaServerUrl"]!);
    }

    [Fact]
    public void SmtpEvent_WritesNonSecretFieldsIntoSmtpSection_ButNotThePassword()
    {
        // Arrange
        SeedFile("{}");
        var service = CreateService();

        // Act
        _bus.Publish(new SmtpSettingsChangedEvent(
            true, "smtp.example.com", 2525, "user", "pass", "Aurena", "from@example.com"));

        // Assert
        var smtp = ReadFile()["Smtp"]!.AsObject();
        Assert.True((bool)smtp["Enabled"]!);
        Assert.Equal("smtp.example.com", (string)smtp["Host"]!);
        Assert.Equal(2525, (int)smtp["Port"]!);
        Assert.Equal("user", (string)smtp["Username"]!);
        Assert.Equal("Aurena", (string)smtp["FromName"]!);
        Assert.Equal("from@example.com", (string)smtp["FromAddress"]!);
        // The password is a secret: it goes to the OS credential store, never the JSON.
        Assert.False(smtp.ContainsKey("Password"));
    }

    [Fact]
    public void ShellEvent_WritesSelectedPluginTab()
    {
        // Arrange
        SeedFile("{}");
        var service = CreateService();

        // Act
        _bus.Publish(new SelectedPluginChangedEvent("Albums"));

        // Assert
        Assert.Equal("Albums", (string)ReadFile()["Shell"]!["LastSelectedPluginTab"]!);
    }

    [Fact]
    public void EqualiserEvent_WritesModeStrategyAndGainsArray()
    {
        // Arrange
        SeedFile("{}");
        var service = CreateService();
        var gains = new[]
        {
            5d,
            4,
            3,
            1,
            -2,
            -1,
            2,
            3,
            4,
            5
        };

        // Act
        _bus.Publish(new EqualiserSettingsChangedEvent(
            true, EqualiserMode.Auto, GenreBlendStrategy.BlendTop2, ["Rock", "Jazz"], [..gains]));

        // Assert — enums persist as their names, gains as a JSON array preserving order.
        var eq = ReadFile()["Equalizer"]!.AsObject();
        Assert.True((bool)eq["Bypassed"]!);
        Assert.Equal("Auto", (string)eq["Mode"]!);
        Assert.Equal("BlendTop2", (string)eq["AutoStrategy"]!);
        Assert.Equal(new[]
        {
            "Rock",
            "Jazz"
        }, eq["SelectedPresetNames"]!.AsArray().Select(n => (string)n!).ToArray());
        Assert.Equal(gains, eq["ManualGains"]!.AsArray().Select(n => (double)n!).ToArray());
    }

    [Fact]
    public void EqualiserEvent_NoPresets_RemovesTheKeys()
    {
        // Arrange — both the list key and the legacy singular key are present; an empty selection clears both.
        SeedFile("""{ "Equalizer": { "SelectedPresetName": "Jazz", "SelectedPresetNames": ["Rock"] } }""");
        var service = CreateService();

        // Act
        _bus.Publish(new EqualiserSettingsChangedEvent(
            false, EqualiserMode.Manual, GenreBlendStrategy.BlendTop2, [], [..new double[10]]));

        // Assert
        var eq = ReadFile()["Equalizer"]!.AsObject();
        Assert.False(eq.ContainsKey("SelectedPresetName"));
        Assert.False(eq.ContainsKey("SelectedPresetNames"));
    }

    // ── Preservation ─────────────────────────────────────────────────────────────

    [Fact]
    public void Save_PreservesUnrelatedSectionsAndKeys()
    {
        // Arrange — an existing config with an unrelated section and a sibling key in Crossfade.
        SeedFile("""
                 {
                   "Logging": { "Level": "Warning" },
                   "Crossfade": { "Curve": "linear" }
                 }
                 """);
        var service = CreateService();

        // Act
        _bus.Publish(new CrossfadeSettingsChangedEvent(true, 3));

        // Assert — the unrelated section and the untouched sibling key both survive.
        var root = ReadFile();
        Assert.Equal("Warning", (string)root["Logging"]!["Level"]!);
        Assert.Equal("linear", (string)root["Crossfade"]!["Curve"]!);
        Assert.True((bool)root["Crossfade"]!["Enabled"]!);
    }

    [Fact]
    public void Save_OverwritesExistingValuesInSection()
    {
        // Arrange — Crossfade already has stale values.
        SeedFile("""{ "Crossfade": { "Enabled": false, "DurationSeconds": 99 } }""");
        var service = CreateService();

        // Act
        _bus.Publish(new CrossfadeSettingsChangedEvent(true, 2));

        // Assert
        var crossfade = ReadFile()["Crossfade"]!.AsObject();
        Assert.True((bool)crossfade["Enabled"]!);
        Assert.Equal(2, (int)crossfade["DurationSeconds"]!);
    }

    // ── Public Register API ──────────────────────────────────────────────────────

    [Fact]
    public void Register_CustomEvent_WritesToItsSection()
    {
        // Arrange
        SeedFile("{}");
        var service = CreateService();
        service.Register<TestSettingsEvent>("Custom", (e, s) => s["Value"] = e.Value);

        // Act
        _bus.Publish(new TestSettingsEvent("hello"));

        // Assert
        Assert.Equal("hello", (string)ReadFile()["Custom"]!["Value"]!);
    }

    [Fact]
    public void Register_NestedSection_CreatesNestedObjects()
    {
        // Arrange — a colon-delimited section name nests objects (Parent → Child).
        SeedFile("{}");
        var service = CreateService();
        service.Register<TestSettingsEvent>("Parent:Child", (e, s) => s["Key"] = e.Value);

        // Act
        _bus.Publish(new TestSettingsEvent("nested"));

        // Assert
        Assert.Equal("nested", (string)ReadFile()["Parent"]!["Child"]!["Key"]!);
    }

    // ── Resilience ───────────────────────────────────────────────────────────────

    [Fact]
    public void Save_MissingFile_DoesNotThrow_AndLeavesNoFile()
    {
        // Arrange — no settings file on disk (the read inside the save will fail and be swallowed).
        var service = CreateService();

        // Act — publishing must not throw even though there is nothing to read/write.
        _bus.Publish(new CrossfadeSettingsChangedEvent(true, 1));

        // Assert — the failure was handled; no settings file was created.
        Assert.False(File.Exists(_settingsPath));
    }

    // A test-only settings event for the public Register API.
    private sealed record TestSettingsEvent(string Value) : AppEvent;
}