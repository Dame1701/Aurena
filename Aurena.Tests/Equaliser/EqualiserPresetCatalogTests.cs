// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;
using Aurena.Core.Equaliser;
using Microsoft.Extensions.Logging;

namespace Aurena.Tests.Equaliser;

// The built-in catalog is an embedded JSON resource. These tests assert it loads, parses, and that
// every curve is the right width — a malformed gains row would silently mis-apply at runtime otherwise.
public sealed class EqualiserPresetCatalogTests
{
    private readonly JsonEqualiserPresetCatalog _catalog = new();

    [Fact]
    public void Catalog_LoadsAllBuiltInPresets()
    {
        Assert.Contains(_catalog.Presets, p => p.Name == "Flat");
        Assert.Contains(_catalog.Presets, p => p.Name == "Rock");
        Assert.Contains(_catalog.Presets, p => p.Name == "Electronic/Dance");
        Assert.Equal(17, _catalog.Presets.Count);
    }

    [Fact]
    public void EveryPreset_HasExactlyOneGainPerBand()
    {
        Assert.All(_catalog.Presets, p => Assert.Equal(EqualiserSettings.BandCount, p.Gains.Length));
    }

    [Fact]
    public void Find_IsCaseInsensitive_AndReturnsTheCurve()
    {
        var rock = _catalog.Find("rOcK");

        Assert.NotNull(rock);
        Assert.Equal("Rock", rock!.Name);
        Assert.Equal(5, rock.Gains[0]);
        Assert.Contains("rock", rock.GenreAliases);
    }

    [Fact]
    public void Find_UnknownName_ReturnsNull()
    {
        Assert.Null(_catalog.Find("nope"));
        Assert.Null(_catalog.Find(null));
    }

    [Fact]
    public void Flat_HasNoGenreAliases()
    {
        var flat = _catalog.Find("Flat");

        Assert.NotNull(flat);
        Assert.Empty(flat!.GenreAliases);
        Assert.All(flat.Gains, g => Assert.Equal(0, g));
    }

    [Fact]
    public void UserFile_Missing_IsSeededFromDefaults_ThenLoaded()
    {
        var path = Path.Combine(Path.GetTempPath(), $"eq-presets-{Guid.NewGuid():N}.json");
        try
        {
            // Act — first launch: the file does not exist yet.
            var catalog = new JsonEqualiserPresetCatalog(path);

            // Assert — the defaults were written out and the catalog matches them.
            Assert.True(File.Exists(path));
            Assert.Equal(_catalog.Presets.Count, catalog.Presets.Count);
            Assert.Contains(catalog.Presets, p => p.Name == "Voice");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void UserFile_Present_IsLoadedAndNotOverwritten()
    {
        var path = Path.Combine(Path.GetTempPath(), $"eq-presets-{Guid.NewGuid():N}.json");
        const string userJson = """[{"Name":"My Preset","Gains":[1,2,3,4,5,6,7,8,9,10],"GenreAliases":["mine"]}]""";
        File.WriteAllText(path, userJson);
        try
        {
            // Act — a user-edited file already exists.
            var catalog = new JsonEqualiserPresetCatalog(path);

            // Assert — the user's catalog is served verbatim, not reseeded from defaults.
            Assert.Equal(userJson, File.ReadAllText(path));
            var preset = Assert.Single(catalog.Presets);
            Assert.Equal("My Preset", preset.Name);
            Assert.Contains("mine", preset.GenreAliases);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void UserFile_Corrupt_FallsBackToDefaults_LogsAWarning_AndLeavesTheFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"eq-presets-{Guid.NewGuid():N}.json");
        const string garbage = "{ not valid json";
        File.WriteAllText(path, garbage);
        var logger = new CapturingLogger<JsonEqualiserPresetCatalog>();
        try
        {
            // Act — the user hand-edited the file into invalid JSON.
            var catalog = new JsonEqualiserPresetCatalog(path, logger);

            // Assert — the built-in defaults are served, a warning is logged so the user can see
            // something is wrong, and the bad file is left for them to fix.
            Assert.Equal(_catalog.Presets.Count, catalog.Presets.Count);
            Assert.Equal(garbage, File.ReadAllText(path));
            Assert.Contains(LogLevel.Warning, logger.Levels);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // Minimal spy: records the levels logged. Avoids matching ILogger's generic Log<TState> via a mock.
    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<LogLevel> Levels { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
            => Levels.Add(logLevel);
    }
}