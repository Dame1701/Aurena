// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Audio.Events;
using Aurena.Audio.Playback;
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.Playback;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aurena.Tests.Services;

// Restoring the "Up Next" queue must drop entries whose track was deleted since it was saved — the row carries
// a denormalised name/path, so without the filter a phantom entry would reappear in the queue and fail only
// when played. A row whose source isn't loaded this run is kept (can't prove it's orphaned).
public sealed class PlayQueuePersisterRestoreTests
{
    private static readonly SourceId Source = SharedTestData.Source;
    private static readonly SourceId UnknownSource = SourceId.Generate();

    private readonly SyncBus _bus = new();
    private readonly IPlayQueueStore _store = Substitute.For<IPlayQueueStore>();

    [Fact]
    public async Task Restore_drops_entries_whose_track_no_longer_exists()
    {
        var live = Entry("Live");
        var gone = Entry("Gone");
        _store.LoadAsync().Returns([live, gone]);

        // The source still holds only the live track.
        await RestoreAsync(FakeSource(Source, live.TrackId));

        var restored = Assert.IsType<RestorePlayQueueRequestedEvent>(
            Assert.Single(_bus.Published, e => e is RestorePlayQueueRequestedEvent));
        var entry = Assert.Single(restored.Entries);
        Assert.Equal(live.EntryId, entry.EntryId);
    }

    [Fact]
    public async Task Restore_keeps_entries_whose_source_is_not_loaded()
    {
        // No ITrackSource for UnknownSource this run, so we can't prove its track is gone — it must survive.
        var fromUnloaded = Entry("Unloaded", UnknownSource);
        _store.LoadAsync().Returns([fromUnloaded]);

        await RestoreAsync(FakeSource(Source /* holds nothing relevant */));

        var restored = Assert.IsType<RestorePlayQueueRequestedEvent>(
            Assert.Single(_bus.Published, e => e is RestorePlayQueueRequestedEvent));
        Assert.Equal(fromUnloaded.EntryId, Assert.Single(restored.Entries).EntryId);
    }

    [Fact]
    public async Task Restore_publishes_nothing_when_every_entry_is_orphaned()
    {
        _store.LoadAsync().Returns([Entry("Gone")]);

        await RestoreAsync(FakeSource(Source /* holds nothing */));

        Assert.DoesNotContain(_bus.Published, e => e is RestorePlayQueueRequestedEvent);
    }

    private async Task RestoreAsync(params ITrackSource[] sources)
    {
        var persister = new PlayQueuePersister(
            new PlayQueueService(_bus), _store, sources, _bus, NullLogger<PlayQueuePersister>.Instance);

        // StartAsync runs the restore; StopAsync tears down the worker it starts (PersistRows is empty here).
        await persister.StartAsync(CancellationToken.None);
        await persister.StopAsync(CancellationToken.None);
    }

    private static ITrackSource FakeSource(SourceId sourceId, params TrackId[] held)
    {
        var source = Substitute.For<ITrackSource>();
        source.SourceId.Returns(sourceId);
        var heldSet = held.Select(t => t.ToString()).ToHashSet();
        source.FilterExistingAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(ci => (IReadOnlySet<string>)ci.Arg<IReadOnlyList<string>>().Where(heldSet.Contains).ToHashSet());
        return source;
    }

    private static PlayQueueEntry Entry(string name, SourceId? source = null) => new()
    {
        EntryId = Guid.NewGuid(),
        CollectionId = Guid.NewGuid(),
        CollectionName = "Album",
        SourceId = source ?? Source,
        TrackId = TrackId.Generate(),
        TrackName = name,
        MediaPoolId = MediaPoolId.Generate(),
        FilePath = $"Artist/Album/{name}.flac",
        DurationTicks = TimeSpan.FromMinutes(3).Ticks,
        SubsongIndex = 0
    };
}
