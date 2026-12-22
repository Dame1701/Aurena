// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.Extensions.DependencyInjection;
using Scrobbling.Plugin.Data.Models;
using Scrobbling.Plugin.Data.Repository;
using Scrobbling.Plugin.Scrobbling;

namespace Scrobbling.Plugin.Data;

/// <summary>
///     SQLite-backed <see cref="IScrobbleQueue" />: enqueuing writes one durable
///     <see cref="PendingListen" /> row <b>per active destination</b> and commits. Each row is delivered and
///     retried independently, so a listen that ListenBrainz accepts but Last.fm can't (or vice versa) is
///     never re-sent to the service that already took it. Called from the eligibility tracker's serial bus
///     lane, so it owns its own short-lived scope and commits immediately (mirrors PlaybackHistoryRecorder).
/// </summary>
internal sealed class DurableScrobbleQueue(IServiceScopeFactory scopeFactory, IEnumerable<IScrobbler> scrobblers)
    : IScrobbleQueue
{
    private readonly IReadOnlyList<IScrobbler> _scrobblers = scrobblers.ToList();

    public async Task EnqueueAsync(Listen listen, CancellationToken ct)
    {
        var targets = _scrobblers.Where(s => s.IsActive).Select(s => s.Target).ToList();
        if (targets.Count == 0)
        {
            return;
        }

        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ScrobbleContext>();
        foreach (var target in targets)
        {
            context.PendingListens.Add(new PendingListen
            {
                Target = target,
                TrackName = listen.TrackName,
                ArtistName = listen.ArtistName,
                ReleaseName = listen.ReleaseName,
                DurationTicks = listen.Duration.Ticks,
                ListenedAtUtc = listen.ListenedAtUtc
            });
        }

        await context.SaveChangesAsync(ct);
    }
}