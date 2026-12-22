// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

/// <summary>
///     Aurena took charge of the output device's own volume, or gave it back.
///     <para>
///         <paramref name="LevelBeforeAurena" /> is what the device was on before we first moved it, or
///         null once it has been put back. It is published so it can be <i>persisted</i>, which is the
///         whole point: the device's level is machine-wide state with no owner, and a process that is
///         killed or crashes leaves it wherever Aurena last put it. An in-memory restore point dies with
///         the process that needed it; a remembered one lets the next run put the device right.
///     </para>
///     <para>
///         Integration, not domain: the host's SettingsPersistenceService names it concretely to write it
///         into the AudioOutput section.
///     </para>
/// </summary>
public sealed record DeviceVolumeRestorePointChangedEvent(float? LevelBeforeAurena)
    : AppEvent, IIntegrationEvent;
