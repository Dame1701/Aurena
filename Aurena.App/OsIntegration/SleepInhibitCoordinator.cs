// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Playback;

namespace Aurena.OsIntegration;

/// <summary>
///     Holds the machine awake while something is playing, and lets it sleep again the moment nothing is.
///     <para>
///         One event and one question, which is why it is its own subscriber rather than another job for
///         <see cref="NowPlayingCoordinator" />: the two settings are independent (someone may want the
///         sleep hold without handing the OS a now-playing card), and so are the seams behind them.
///     </para>
///     <para>
///         <see cref="MediaPlayerStateChangedEvent" /> is published with <c>PublishSync</c>, so the handler
///         is registered with <c>SubscribeAsync</c> — see <see cref="NowPlayingCoordinator" /> for why.
///     </para>
/// </summary>
internal sealed class SleepInhibitCoordinator
{
    private readonly ISleepInhibitor _inhibitor;
    private readonly List<IDisposable> _subscriptions = [];

    // Lane-owned, written only in the handlers below.
    private bool _held;
    private bool _preventSleep;
    private PlayerState _state;

    public SleepInhibitCoordinator(
        IMemoryMessageBus messageBus, ISleepInhibitor inhibitor, OsIntegrationSettings settings)
    {
        _inhibitor = inhibitor;
        _preventSleep = settings.PreventSleep;

        _subscriptions.Add(messageBus.SubscribeAsync<MediaPlayerStateChangedEvent>(OnStateChangedAsync));
        _subscriptions.Add(messageBus.SubscribeAsync<OsIntegrationSettingsChangedEvent>(OnSettingsChangedAsync));

        // Nothing is playing at start-up, so there is nothing to hold yet — but the setting is applied here
        // so a user who enables it mid-album gets the hold without waiting for the next track.
        Apply();
    }

    /// <summary>
    ///     Lets the machine sleep again and stops listening. Called from the shutdown sequence; the
    ///     subscriptions go first, so nothing new can arrive on the lane behind the release. Kept
    ///     <c>internal</c> for the reason given on <see cref="NowPlayingCoordinator.ShutDown" />.
    /// </summary>
    internal void ShutDown()
    {
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        _subscriptions.Clear();

        if (!_held)
        {
            return;
        }

        _held = false;
        _inhibitor.Release();
    }

    private Task OnStateChangedAsync(MediaPlayerStateChangedEvent e)
    {
        _state = e.State;
        Apply();
        return Task.CompletedTask;
    }

    private Task OnSettingsChangedAsync(OsIntegrationSettingsChangedEvent e)
    {
        _preventSleep = e.PreventSleep;
        Apply();
        return Task.CompletedTask;
    }

    // Paused counts as sleepable: a pause left on overnight is exactly the case where the machine should be
    // allowed to suspend.
    private void Apply()
    {
        var wanted = _preventSleep && _inhibitor.IsSupported && _state == PlayerState.Playing;
        if (wanted == _held)
        {
            return;
        }

        _held = wanted;
        if (wanted)
        {
            _inhibitor.Acquire();
        }
        else
        {
            _inhibitor.Release();
        }
    }
}
