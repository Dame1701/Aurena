// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Aurena.Audio.Events;

/// <summary>
///     Asks <c>AudioOutputCoordinator</c> to check the audio device against the output setting and put the
///     two back in step. Published by the coordinator to itself, from the two places that know they may be
///     out of step: the platform reporting that the device moved, and start-up, where a stored rate has
///     never been applied to a device nobody has looked at yet.
///     <para>
///         <paramref name="DeviceMoved" /> separates those two, because they want opposite things from a
///         device that disagrees with the setting. At start-up the setting is right and the device has not
///         been asked yet, so it is moved. When the platform reports a change, someone has just set the rate
///         themselves, and moving it back would be a fight rather than a reconcile — so Aurena gives way
///         instead. Conflating them threw the stored rate away on every launch.
///     </para>
///     <para>
///         A command rather than a notification — it asks for work rather than announcing something that
///         happened — and a bus round trip rather than a direct call because both publishers are off the
///         coordinator's serial lane. The device notification arrives on a CoreAudio thread and start-up
///         runs on the launch thread, while the reconcile writes state the lane owns (AURBUS002).
///     </para>
/// </summary>
internal sealed record OutputDeviceReconcileRequestedEvent(bool DeviceMoved)
    : AppEvent, IDomainEvent, IAppCommand;
