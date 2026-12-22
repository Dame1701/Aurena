// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Avalonia.Threading;
using ReactiveUI;

namespace Aurena.UI.Common;

/// <summary>
///     Drives the flashing transport banner shown when the track that is supposedly playing is silent —
///     because no engine is registered for its type, or because an engine took it and GStreamer had no
///     decoder for what was inside. Either way the user otherwise just hears nothing and can't tell why.
///     <para>
///         The banner simply mirrors <see cref="PlaybackWarningEvent" />: it shows while a reason stands
///         and clears the instant a real engine plays (or playback stops), so it is driven entirely by what
///         is actually playing, with no per-track bookkeeping and nothing to clear by hand.
///     </para>
/// </summary>
public class PlaybackWarningViewModel : ViewModelBase
{
    public PlaybackWarningViewModel(IMemoryMessageBus messageBus, IDispatcher dispatcher)
        : base(dispatcher, messageBus)
    {
        // SubscribeOnUi marshals every delivery onto the UI thread, so the handler mutates bound state
        // directly — no per-call OnUi, and the subscription's lifetime is owned by the base.
        SubscribeOnUi<PlaybackWarningEvent>(OnPlaybackWarning);
    }

    /// <summary>All-caps banner text while a track is playing silently, or null when playback is fine.</summary>
    public string? Warning { get; private set; }

    public bool IsVisible => Warning is not null;

    private void OnPlaybackWarning(PlaybackWarningEvent e)
        => SetWarning(WarningFor(e.Kind, e.Detail));

    // Each reason wants something different of the user, so each says something different. A missing plugin
    // or decoder is the install to fix and the file is fine; a failed or missing file is the other way round.
    // GStreamer's own description ("Wavpack decoder") is used verbatim rather than re-worded from the caps,
    // since it is already the name a person would search for — but nothing else here quotes the underlying
    // error, which talks about streams and pipelines and would only tell the user about our plumbing.
    private static string? WarningFor(PlaybackWarningKind kind, string detail)
    {
        var subject = detail.Trim();
        return kind switch
        {
            PlaybackWarningKind.NoEngine => "WARNING: NO PLUGIN REGISTERED FOR "
                                            + (subject.Length == 0 ? "THIS FILE TYPE" : $".{subject.ToUpperInvariant()}"),
            PlaybackWarningKind.MissingDecoder => "WARNING: THIS INSTALL IS MISSING THE "
                                                  + (subject.Length == 0 ? "DECODER FOR THIS FILE" : subject.ToUpperInvariant()),
            PlaybackWarningKind.Failed => "WARNING: THIS TRACK COULD NOT BE PLAYED",
            PlaybackWarningKind.FileMissing => "WARNING: THIS TRACK'S FILE IS MISSING",
            _ => null
        };
    }

    private void SetWarning(string? value)
    {
        if (Warning == value)
        {
            return;
        }

        Warning = value;
        this.RaisePropertyChanged(nameof(Warning));
        this.RaisePropertyChanged(nameof(IsVisible));
    }
}