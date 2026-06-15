using Aurena.Playlists.Models;
using Aurena.Playlists.Services;

namespace Aurena.Playlists.Tests;

// A no-op refresher for tests that don't exercise re-run-on-open. RefreshedPlaylists records calls so a
// test can assert a refresh was requested when it cares.
internal sealed class StubSmartPlaylistRefresher : ISmartPlaylistRefresher
{
    public List<Playlist> RefreshedPlaylists { get; } = [];

    public Task RefreshAsync(Playlist playlist)
    {
        RefreshedPlaylists.Add(playlist);
        return Task.CompletedTask;
    }
}
