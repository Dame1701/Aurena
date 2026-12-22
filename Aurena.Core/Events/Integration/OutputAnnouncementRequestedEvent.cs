// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

/// <summary>
///     Asks <c>AudioOutputCoordinator</c> to say what the output is doing now.
///     <para>
///         Published by the coordinator to itself from the one place that knows the pipeline settled but
///         is not on its lane: the bridge's format notification, which arrives on whichever thread
///         completed the rebuild.
///     </para>
///     <para>
///         Also asked by a readout as it is built, with <paramref name="EvenIfUnchanged" />. The audio
///         services are activated before the main window, so the announcement describing the mode at
///         startup is made to a bus nobody is listening on yet — and since an identical one is dropped on
///         purpose, a strip built afterwards had nothing to catch up with and said nothing about
///         bit-perfect output until the mode was switched off and on by hand. A readout asks for itself
///         because it can be built more than once and at any moment: the mini player, a shell-mode change.
///     </para>
///     <para>
///         A bus round trip rather than a direct call, for the reason
///         <see cref="OutputDeviceReconcileRequestedEvent" /> gives: announcing reads the mode, the hold
///         and the device's volume capability and writes the last-announced record, all of which the lane
///         owns (AURBUS002). Announcing straight from the rebuild thread raced the lane's own
///         announcement, and since an identical announcement is deliberately dropped, whichever of the two
///         landed second was the one that stuck — so the strip could be left describing a state the
///         output had already left.
///     </para>
/// </summary>
/// <param name="EvenIfUnchanged">
///     Whether to answer with an announcement identical to the last one. False for the coordinator's own
///     prompts, which rely on the identical-announcement guard: repeating one unprompted is what put the
///     Output editor's rate picker in a loop with its own items. True for a readout asking what the output
///     is doing, where an unchanged answer is precisely the one it has never heard.
/// </param>
public sealed record OutputAnnouncementRequestedEvent(bool EvenIfUnchanged = false)
    : AppEvent, IIntegrationEvent, IAppCommand;
