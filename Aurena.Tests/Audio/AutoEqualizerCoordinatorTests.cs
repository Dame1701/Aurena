using Aurena.Audio;
using Aurena.Core.Abstractions;
using Aurena.Core.Configuration;
using Aurena.Core.Equalizer;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Audio;

// The coordinator turns track changes into auto-EQ curves. Tests drive it through the synchronous bus
// and assert observable behaviour: it only acts in Auto mode, reads the playing collection's genres,
// publishes the resolved curve + label, de-dupes identical genre sets, and follows live mode changes.
public sealed class AutoEqualizerCoordinatorTests
{
    private readonly SyncBus _bus = new();
    private readonly JsonEqualizerPresetCatalog _catalog = new();
    private readonly GenrePresetResolver _resolver;

    public AutoEqualizerCoordinatorTests()
    {
        _resolver = new GenrePresetResolver(_catalog);
    }

    private AutoEqualizerCoordinator CreateCoordinator(EqualizerSettings settings)
        => new(
            _bus, _resolver, settings, NullLogger<AutoEqualizerCoordinator>.Instance);

    private void ChangeTrack(TrackCollection collection)
    {
        _bus.PublishTrackChange(collection, 0);
    }

    [Fact]
    public void Auto_OnTrackChange_PublishesResolvedCurveAndLabel()
    {
        // Arrange
        _ = CreateCoordinator(new EqualizerSettings
        {
            Mode = EqualizerMode.Auto
        });

        // Act
        ChangeTrack(new GenredCollection(["Rock"]));

        // Assert
        var applied = _bus.Published.OfType<EqualizerGainsChangedEvent>().Single();
        Assert.Equal("Auto: Rock", applied.SourceLabel);
        Assert.Equal(_catalog.Find("Rock")!.Gains, applied.Gains);
    }

    [Fact]
    public void Manual_OnTrackChange_DoesNothing()
    {
        // Arrange
        _ = CreateCoordinator(new EqualizerSettings
        {
            Mode = EqualizerMode.Manual
        });

        // Act
        ChangeTrack(new GenredCollection(["Rock"]));

        // Assert
        Assert.Empty(_bus.Published.OfType<EqualizerGainsChangedEvent>());
    }

    [Fact]
    public void Auto_CollectionWithoutGenres_FallsBackToFlat()
    {
        // Arrange
        _ = CreateCoordinator(new EqualizerSettings
        {
            Mode = EqualizerMode.Auto
        });

        // Act — a plain collection that doesn't implement IGenredCollection.
        ChangeTrack(new TrackCollection
        {
            Name = "Module"
        });

        // Assert
        var applied = _bus.Published.OfType<EqualizerGainsChangedEvent>().Single();
        Assert.Equal("Auto: Flat", applied.SourceLabel);
    }

    [Fact]
    public void Auto_IdenticalGenreSet_OnlyPublishesOnce()
    {
        // Arrange
        _ = CreateCoordinator(new EqualizerSettings
        {
            Mode = EqualizerMode.Auto
        });

        // Act — two different albums sharing the same genres.
        ChangeTrack(new GenredCollection(["Rock"]));
        ChangeTrack(new GenredCollection(["Rock"]));

        // Assert — the curve didn't change, so it isn't re-applied.
        Assert.Single(_bus.Published.OfType<EqualizerGainsChangedEvent>());
    }

    [Fact]
    public void SwitchingToAutoAtRuntime_TakesEffectOnNextTrack()
    {
        // Arrange — starts in Manual.
        var settings = new EqualizerSettings
        {
            Mode = EqualizerMode.Manual
        };
        _ = CreateCoordinator(settings);

        // Act — user switches to Auto (persistence event), then a track changes.
        _bus.Publish(new EqualizerSettingsChangedEvent(
            false, EqualizerMode.Auto, GenreBlendStrategy.BlendTop2, [], [..new double[10]]));
        ChangeTrack(new GenredCollection(["Jazz"]));

        // Assert
        var applied = _bus.Published.OfType<EqualizerGainsChangedEvent>().Single();
        Assert.Equal("Auto: Jazz", applied.SourceLabel);
    }

    [Fact]
    public void SwitchingToAuto_AppliesImmediatelyToTheCurrentTrack()
    {
        // Arrange — a track is playing while in Manual.
        _ = CreateCoordinator(new EqualizerSettings
        {
            Mode = EqualizerMode.Manual
        });
        ChangeTrack(new GenredCollection(["Rock"]));
        Assert.Empty(_bus.Published.OfType<EqualizerGainsChangedEvent>());

        // Act — user switches to Auto; no new track change.
        _bus.Publish(new EqualizerSettingsChangedEvent(
            false, EqualizerMode.Auto, GenreBlendStrategy.BlendTop2, [], [..new double[10]]));

        // Assert — the current track's curve is applied right away.
        var applied = _bus.Published.OfType<EqualizerGainsChangedEvent>().Single();
        Assert.Equal("Auto: Rock", applied.SourceLabel);
    }

    [Fact]
    public void ChangingStrategyWhileInAuto_ReappliesToTheCurrentTrack()
    {
        // Arrange — playing in Auto with a multi-genre track.
        _ = CreateCoordinator(new EqualizerSettings
        {
            Mode = EqualizerMode.Auto,
            AutoStrategy = GenreBlendStrategy.FirstMatch
        });
        ChangeTrack(new GenredCollection(["Rock", "Jazz"]));
        var firstMatch = _bus.Published.OfType<EqualizerGainsChangedEvent>().Single();

        // Act — switch the blend strategy mid-playback.
        _bus.Publish(new EqualizerSettingsChangedEvent(
            false, EqualizerMode.Auto, GenreBlendStrategy.BlendAll, [], [..new double[10]]));

        // Assert — a fresh curve is applied for the new strategy without a track change.
        var applied = _bus.Published.OfType<EqualizerGainsChangedEvent>().Last();
        Assert.NotSame(firstMatch, applied);
        Assert.Equal(2, _bus.Published.OfType<EqualizerGainsChangedEvent>().Count());
    }

    [Fact]
    public void SwitchingToAuto_WithNothingPlaying_DoesNothing()
    {
        // Arrange — no track has played.
        _ = CreateCoordinator(new EqualizerSettings
        {
            Mode = EqualizerMode.Manual
        });

        // Act
        _bus.Publish(new EqualizerSettingsChangedEvent(
            false, EqualizerMode.Auto, GenreBlendStrategy.BlendTop2, [], [..new double[10]]));

        // Assert — nothing to resolve against.
        Assert.Empty(_bus.Published.OfType<EqualizerGainsChangedEvent>());
    }

    [Fact]
    public void Auto_WhenPlayingCollectionGenresChange_ReResolvesInPlace()
    {
        // Arrange — playing in Auto with no genres yet (e.g. before a scan), so the curve is flat.
        _ = CreateCoordinator(new EqualizerSettings
        {
            Mode = EqualizerMode.Auto
        });
        var collection = new GenredCollection([])
        {
            CollectionId = Guid.NewGuid()
        };
        ChangeTrack(collection);
        Assert.Equal("Auto: Flat", _bus.Published.OfType<EqualizerGainsChangedEvent>().Single().SourceLabel);

        // Act — a scan fills the genres in and announces them.
        _bus.Publish(new PlayingCollectionGenresChangedEvent(collection.CollectionId, ["Rock"]));

        // Assert — the curve is re-resolved without a track change.
        var applied = _bus.Published.OfType<EqualizerGainsChangedEvent>().Last();
        Assert.Equal("Auto: Rock", applied.SourceLabel);
        Assert.Equal(2, _bus.Published.OfType<EqualizerGainsChangedEvent>().Count());
    }

    [Fact]
    public void Auto_GenresChangeForADifferentCollection_DoesNothing()
    {
        // Arrange
        _ = CreateCoordinator(new EqualizerSettings
        {
            Mode = EqualizerMode.Auto
        });
        var playing = new GenredCollection([])
        {
            CollectionId = Guid.NewGuid()
        };
        ChangeTrack(playing);
        var before = _bus.Published.OfType<EqualizerGainsChangedEvent>().Count();

        // Act — genres changed on some other album, not the one playing.
        _bus.Publish(new PlayingCollectionGenresChangedEvent(Guid.NewGuid(), ["Rock"]));

        // Assert
        Assert.Equal(before, _bus.Published.OfType<EqualizerGainsChangedEvent>().Count());
    }

    [Fact]
    public void BypassedAuto_OnTrackChange_DoesNothing()
    {
        // Arrange — Auto mode but bypassed, so the engine must stay flat.
        _ = CreateCoordinator(new EqualizerSettings
        {
            Bypassed = true,
            Mode = EqualizerMode.Auto
        });

        // Act
        ChangeTrack(new GenredCollection(["Rock"]));

        // Assert
        Assert.Empty(_bus.Published.OfType<EqualizerGainsChangedEvent>());
    }

    [Fact]
    public void UnbypassingWhileInAuto_AppliesToTheCurrentTrack()
    {
        // Arrange — a track is playing in Auto but bypassed (nothing applied yet).
        _ = CreateCoordinator(new EqualizerSettings
        {
            Bypassed = true,
            Mode = EqualizerMode.Auto
        });
        ChangeTrack(new GenredCollection(["Rock"]));
        Assert.Empty(_bus.Published.OfType<EqualizerGainsChangedEvent>());

        // Act — user switches bypass off (still in Auto).
        _bus.Publish(new EqualizerSettingsChangedEvent(
            false, EqualizerMode.Auto, GenreBlendStrategy.BlendTop2, [], [..new double[10]]));

        // Assert — the current track's curve is applied right away.
        var applied = _bus.Published.OfType<EqualizerGainsChangedEvent>().Single();
        Assert.Equal("Auto: Rock", applied.SourceLabel);
    }

    [Fact]
    public void Manual_GenresChange_DoesNothing()
    {
        // Arrange
        _ = CreateCoordinator(new EqualizerSettings
        {
            Mode = EqualizerMode.Manual
        });
        var collection = new GenredCollection([])
        {
            CollectionId = Guid.NewGuid()
        };
        ChangeTrack(collection);

        // Act
        _bus.Publish(new PlayingCollectionGenresChangedEvent(collection.CollectionId, ["Rock"]));

        // Assert — auto-mode is off, so nothing is applied.
        Assert.Empty(_bus.Published.OfType<EqualizerGainsChangedEvent>());
    }

    // Minimal TrackCollection that advertises genres for the resolver.
    private sealed class GenredCollection(IReadOnlyList<string> genres) : TrackCollection, IGenredCollection
    {
        public IReadOnlyList<string> Genres { get; } = genres;
    }
}