using Aurena.Core.Configuration;
using Aurena.Core.Equalizer;

namespace Aurena.Tests.Equalizer;

// The built-in catalog is an embedded JSON resource. These tests assert it loads, parses, and that
// every curve is the right width — a malformed gains row would silently mis-apply at runtime otherwise.
public sealed class EqualizerPresetCatalogTests
{
    private readonly JsonEqualizerPresetCatalog _catalog = new();

    [Fact]
    public void Catalog_LoadsAllBuiltInPresets()
    {
        Assert.Contains(_catalog.Presets, p => p.Name == "Flat");
        Assert.Contains(_catalog.Presets, p => p.Name == "Rock");
        Assert.Contains(_catalog.Presets, p => p.Name == "Electronic/Dance");
        Assert.Equal(16, _catalog.Presets.Count);
    }

    [Fact]
    public void EveryPreset_HasExactlyOneGainPerBand()
    {
        Assert.All(_catalog.Presets, p => Assert.Equal(EqualizerSettings.BandCount, p.Gains.Length));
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
}
