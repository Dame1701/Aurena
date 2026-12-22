// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.ComponentModel;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Avalonia.Threading;
using ReactiveUI;

namespace Aurena.UI.Common;

/// <summary>
///     Whether anything is allowed to alter the samples on their way to the device — the one answer every
///     control that works <i>by</i> altering them binds to.
///     <para>
///         Deliberately named for the capability rather than the mode that withdraws it. A volume fader
///         has no business knowing what bit-perfect output is; it needs to know whether it does anything
///         and what to say when it does not. Asking the question this way means a future mode that also
///         suspends processing needs no change to a single control, and that the rule — which states of
///         which mode count — is written once here instead of at each control.
///     </para>
///     <para>
///         <b>This reports the outcome, not the request.</b> It follows what the pipeline actually
///         reconfigured to, so a control goes inert when the stage really left the chain. The one place
///         that must not use it is the editor of the setting itself: that greys its own sections the
///         instant the box is ticked, ahead of the pipeline, which is the right behaviour there and the
///         wrong one everywhere else.
///     </para>
/// </summary>
public interface IAudioProcessingAvailability : INotifyPropertyChanged
{
    /// <summary>Whether a stage that alters samples would do anything if it were used.</summary>
    bool IsAvailable { get; }

    /// <summary>
    ///     Why nothing may alter the samples, or null when something may. Written for a listener rather
    ///     than for a developer, because it is shown to one — bind it straight to a tooltip, with the
    ///     control's own ordinary description as the binding's <c>TargetNullValue</c>.
    /// </summary>
    string? UnavailableReason { get; }
}

/// <summary>
///     The live answer, from the stage that decided it. Public for the host's DI registration; everything
///     else depends on <see cref="IAudioProcessingAvailability" />.
/// </summary>
public sealed class AudioProcessingAvailability : ViewModelBase, IAudioProcessingAvailability
{
    /// <summary>
    ///     The one sentence — <b>the cause, and only the cause</b>, in the plainest words that still name
    ///     the mode, since a reader who meets it has already hit a control that will not move and wants
    ///     the reason, not the mechanism. Shared with the settings editor's own disabled-section notice,
    ///     so the reason a control is dead reads the same wherever the reader meets it; this used to be
    ///     four sentences that had to be kept saying the same thing by hand.
    ///     <para>
    ///         What to do about it is left to each site, because it genuinely differs: on the Audio
    ///         Processing page the switch is a few rows further down, and telling a reader already
    ///         looking at it to go to the page they are on is worse than saying nothing. The fader is
    ///         somewhere else entirely and has an alternative of its own to offer. One fact, stated once;
    ///         one remedy, stated where the reader is.
    ///     </para>
    /// </summary>
    internal const string BitPerfectReason = "Disabled while bit-perfect output is on.";

    public AudioProcessingAvailability(
        IMemoryMessageBus messageBus, IDispatcher dispatcher, AudioOutputSettings outputSettings)
        : base(dispatcher, messageBus)
    {
        // Seeded from the setting, and only until the pipeline says otherwise. The outcome is reported
        // when the pipeline reconfigures, which is after the first track starts — but the transport is on
        // screen from launch with a fader that is already dead, and a control that is briefly wrong about
        // itself is worse than one that starts from the request and is corrected.
        IsAvailable = !outputSettings.IsBitPerfect;

        SubscribeOnUi<AudioOutputFormatChangedEvent>(e => Apply(e.BitPerfect == BitPerfectState.Off));
    }

    public bool IsAvailable
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string? UnavailableReason => IsAvailable ? null : BitPerfectReason;

    // Both properties move together, and the pipeline republishes on every rebuild — a track change, a
    // device swap — with the mode usually unchanged. Raising only on a real change keeps a per-track
    // event from becoming a per-track notification storm across every bound control.
    private void Apply(bool available)
    {
        if (IsAvailable == available)
        {
            return;
        }

        IsAvailable = available;
        this.RaisePropertyChanged(nameof(UnavailableReason));
    }
}
