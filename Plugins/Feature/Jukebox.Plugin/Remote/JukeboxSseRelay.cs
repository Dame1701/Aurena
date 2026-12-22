// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core.MessageBus;
using Aurena.Remote;
using Jukebox.Plugin.Events;
using Microsoft.Extensions.Hosting;

namespace Jukebox.Plugin.Remote;

// Runs inside the remote web server (registered by JukeboxRemotePlugin.ConfigureKestrelServices when the
// server is present): translates the plugin's own JukeboxQueueChangedEvent into an SSE broadcast via the
// generic IRemoteBroadcaster. This keeps the remote server free of any jukebox knowledge — the queue
// event and its serialization are owned entirely by the jukebox plugin.
internal sealed class JukeboxSseRelay(IMemoryMessageBus messageBus, IRemoteBroadcaster broadcaster) : IHostedService
{
    public const string QueueChangedEventName = "jukebox-queue-changed";

    private IDisposable? _subscription;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _subscription = messageBus.SubscribeAsync<JukeboxQueueChangedEvent>(OnQueueChangedAsync);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _subscription?.Dispose();
        _subscription = null;
        return Task.CompletedTask;
    }

    private Task OnQueueChangedAsync(JukeboxQueueChangedEvent e)
        => broadcaster.BroadcastAsync(QueueChangedEventName,
            JsonSerializer.Serialize(e.State, JukeboxSseJsonContext.Default.JukeboxState));
}