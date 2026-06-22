// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Avalonia.Threading;
using ReactiveUI;

namespace Aurena.UI.Common;

/// <summary>
///     Drives the flashing transport banner shown when playback falls back to the silent dummy player
///     because no engine is registered for the track's type (e.g. a RetroFormats track when that plugin
///     isn't loaded). Silent dummy playback is effectively an error — without this the user just hears
///     nothing and can't tell why.
///     <para>
///         The banner simply mirrors <see cref="DummyPlaybackChangedEvent" />, which the routing engine
///         raises whenever the active engine changes. So it shows the moment the dummy player takes over,
///         clears the instant a real engine plays (or playback stops), and re-appears for the next
///         unsupported track — driven entirely by what is actually playing, with no per-track bookkeeping.
///     </para>
/// </summary>
public class PlaybackWarningViewModel : ReactiveObject, IDisposable
{
    private readonly IDispatcher _dispatcher;
    private readonly IDisposable _subscription;

    private string? _warning;

    public PlaybackWarningViewModel(IMemoryMessageBus messageBus, IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _subscription = messageBus.Subscribe<DummyPlaybackChangedEvent>(OnDummyPlaybackChanged);
    }

    /// <summary>All-caps banner text while a track is playing silently, or null when playback is fine.</summary>
    public string? Warning => _warning;

    public bool IsVisible => _warning is not null;

    public void Dispose()
    {
        _subscription.Dispose();
    }

    private void OnDummyPlaybackChanged(DummyPlaybackChangedEvent e)
    {
        _dispatcher.Post(() => SetWarning(e.IsFallback ? WarningFor(e.TrackType) : null));
    }

    private static string WarningFor(string trackType)
    {
        var type = string.IsNullOrWhiteSpace(trackType) ? "THIS FILE TYPE" : $".{trackType.ToUpperInvariant()}";
        return $"WARNING: NO PLUGIN REGISTERED FOR {type}";
    }

    private void SetWarning(string? value)
    {
        if (_warning == value)
        {
            return;
        }

        _warning = value;
        this.RaisePropertyChanged(nameof(Warning));
        this.RaisePropertyChanged(nameof(IsVisible));
    }
}
