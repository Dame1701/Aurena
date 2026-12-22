// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TrackIndex;
using Aurena.Core.TypedIds;

namespace Assistant.Plugin.Tests;

// Records everything published so a test can assert what the tool announced. Publish is the only method the
// discovery tools use (directly and via PublishTrackChange); Subscribe/PublishSync are unused here.
internal sealed class RecordingBus : IMemoryMessageBus
{
    public List<object> Published { get; } = [];

    public void Publish<T>(T domainEvent) where T : class => Published.Add(domainEvent);

    public void PublishSync<T>(T domainEvent) where T : class => Published.Add(domainEvent);

    public IDisposable Subscribe<T>(Action<T> handler) => new Noop();

    public IDisposable SubscribeAsync<T>(Func<T, Task> handler) => new Noop();

    private sealed class Noop : IDisposable
    {
        public void Dispose() { }
    }
}

// In-memory facet sources: each list is exposed as an IQueryable so the tools' LINQ (Where/Contains/Distinct/
// OrderBy/ToList) runs LINQ-to-Objects exactly as it would translate against EF — no database needed.
internal sealed class FakeFacetSources : ITrackFacetSources
{
    public IQueryable<TrackFacetRow> Tracks { get; init; } = Enumerable.Empty<TrackFacetRow>().AsQueryable();
    public IQueryable<TrackGenreRow> Genres { get; init; } = Enumerable.Empty<TrackGenreRow>().AsQueryable();
    public IQueryable<TrackPlayHistoryRow> Plays { get; init; } = Enumerable.Empty<TrackPlayHistoryRow>().AsQueryable();
    public IQueryable<TrackRating> Ratings { get; init; } = Enumerable.Empty<TrackRating>().AsQueryable();
}

// Invokes the caller's query against fixed sources — the reader's contract, minus the kernel DbContext scope.
internal sealed class StubFacetReader(ITrackFacetSources sources) : ITrackFacetReader
{
    public Task<T> ReadAsync<T>(
        Func<ITrackFacetSources, CancellationToken, Task<T>> query, CancellationToken cancellationToken = default)
        => query(sources, cancellationToken);
}

// A track source that resolves the tracks it was given by id. Relies on the interface's default
// ResolveManyAsync (which loops ResolveAsync), so the batched path is exercised as the real sources use it.
internal sealed class FakeTrackSource : ITrackSource
{
    private readonly Dictionary<string, ITrack> _byId;

    public FakeTrackSource(SourceId sourceId, IEnumerable<ITrack> tracks)
    {
        SourceId = sourceId;
        _byId = tracks.ToDictionary(t => t.Id.ToString());
    }

    public SourceId SourceId { get; }

    public Task<ITrack?> ResolveAsync(string trackId) => Task.FromResult(_byId.GetValueOrDefault(trackId));
}