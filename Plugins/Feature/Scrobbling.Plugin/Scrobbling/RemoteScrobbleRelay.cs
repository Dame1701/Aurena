// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Microsoft.Extensions.Hosting;

namespace Scrobbling.Plugin.Scrobbling;

/// <summary>
///     Feeds phone plays into the same outbox as local ones: a <see cref="RemotePlaybackScrobbledEvent" />
///     from the Subsonic server is enqueued directly (no eligibility threshold — the mobile client already
///     applied its own before scrobbling). Enqueuing, not sending, so remote plays get the same durable,
///     retry-on-outage delivery as local ones.
/// </summary>
internal sealed class RemoteScrobbleRelay(
    IMemoryMessageBus messageBus,
    IScrobbleQueue queue,
    ScrobbleConfigState config) : IHostedService
{
    private IDisposable? _subscription;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _subscription = messageBus.SubscribeAsync<RemotePlaybackScrobbledEvent>(OnRemoteScrobbleAsync);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _subscription?.Dispose();
        return Task.CompletedTask;
    }

    private async Task OnRemoteScrobbleAsync(RemotePlaybackScrobbledEvent e)
    {
        // Nothing to send while switched off, or without the track/artist ListenBrainz requires.
        if (!config.AnyActive || string.IsNullOrWhiteSpace(e.TrackName) || string.IsNullOrWhiteSpace(e.Artist))
        {
            return;
        }

        await queue.EnqueueAsync(new Listen(e.TrackName, e.Artist, e.Album, e.Duration, e.PlayedAtUtc),
            CancellationToken.None);
    }
}