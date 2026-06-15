using System.Text.Json;
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Remote.Sse;

namespace Aurena.Remote.Tests;

// The SSE payloads are serialized camelCase (the Angular client's convention), so tests deserialize
// case-insensitively — mirroring how the web client reads them.
internal static class RemoteJson
{
    public static readonly JsonSerializerOptions CaseInsensitive = new() { PropertyNameCaseInsensitive = true };

    public static T Deserialize<T>(string json)
    {
        return JsonSerializer.Deserialize<T>(json, CaseInsensitive)!;
    }
}

// Minimal ITrack for building collections in DTO/SSE tests.
internal sealed class FakeTrack : ITrack
{
    public TrackId Id { get; init; } = TrackId.Generate();
    public string SourceId => "test";
    public string Name { get; init; } = string.Empty;
    public int Index { get; init; }
    public int DiscNumber { get; init; } = 1;
    public TimeSpan Duration { get; init; } = TimeSpan.FromMinutes(3);
    public string FilePath => "/x.flac";
    public int SubsongIndex => 0;
}

internal static class FakeCollection
{
    public static TrackCollection With(string name = "Album", string artist = "Artist", uint year = 2000,
        params ITrack[] tracks)
    {
        return new FakeAlbumCollection
        {
            CollectionId = Guid.NewGuid(),
            Name = name,
            Artist = artist,
            Year = year,
            OrderedTracks = tracks.ToList()
        };
    }

    // An album-like collection: carries the artist/year/artwork capabilities the remote mapper reads.
    private sealed class FakeAlbumCollection : TrackCollection, IReleasedCollection, IArtworkCollection
    {
        public string Artist { get; init; } = string.Empty;
        public uint Year { get; init; }
        public string? ArtworkPath { get; init; }
    }
}

// Records every event a producer pushes, so snapshot/relay output can be asserted without HTTP.
internal sealed class RecordingSink : IRemoteEventSink
{
    public List<(string EventName, string Json)> Sent { get; } = [];

    public Task SendAsync(string eventName, string json)
    {
        Sent.Add((eventName, json));
        return Task.CompletedTask;
    }
}
