// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

/// <summary>
///     The output bus configuration changed. Integration, not domain: the host's SettingsPersistenceService
///     names it concretely to persist it, and the PCM bridge in Aurena.Audio applies it.
/// </summary>
public sealed record AudioOutputSettingsChangedEvent(int OutputRate, bool TakesExclusiveControl)
    : AppEvent, IIntegrationEvent;
