// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Aurena.OsIntegration;

/// <summary>
///     How much of itself Aurena hands to the desktop it is running on.
///     <para>
///         Three switches rather than one master, because they are genuinely separate wants — someone may
///         want the Control Centre tile without Aurena taking F8 off another player — and because they map
///         one-to-one onto the tear-down units, so the UI and the back-ends agree for free.
///     </para>
///     <para>
///         All three default <b>off</b>, which is unusual here and deliberate: each one takes something that
///         belongs to the whole machine (a system surface, the media keys, the sleep timer), and the
///         Objective-C shim behind the macOS back-end has yet to run anywhere but the machine it was built
///         on. They flip to on once that is verified on a second Mac.
///     </para>
/// </summary>
internal sealed class OsIntegrationSettings
{
    public const string SectionName = "OsIntegration";

    /// <summary>
    ///     Show what's playing in the operating system's own now-playing surface — the Control Centre tile
    ///     and lock screen on macOS, the media overlay on Windows, the panel widget on Linux.
    /// </summary>
    public bool ShowNowPlaying { get; set; }

    /// <summary>
    ///     Let the keyboard's play/pause and skip keys drive Aurena. Only meaningful alongside
    ///     <see cref="ShowNowPlaying" />: every platform routes those keys to whoever owns the now-playing
    ///     surface, so there is no claim to make without one.
    /// </summary>
    public bool RespondToMediaKeys { get; set; }

    /// <summary>Keep the computer awake for as long as something is playing. Independent of the other two.</summary>
    public bool PreventSleep { get; set; }
}

/// <summary>
///     The desktop-integration switches were edited.
///     <para>
///         Domain, not integration: its concrete subscribers — <see cref="NowPlayingCoordinator" /> and
///         <see cref="SleepInhibitCoordinator" /> — both live in the host alongside it, and the generic
///         <c>AddSettingsPersistence&lt;T&gt;</c> subscriber that saves it does not make it a cross-assembly
///         contract (see CLAUDE.md, Events). A past-tense notification, so no <c>IAppCommand</c>.
///     </para>
/// </summary>
internal sealed record OsIntegrationSettingsChangedEvent(
    bool ShowNowPlaying, bool RespondToMediaKeys, bool PreventSleep) : AppEvent, IDomainEvent;
