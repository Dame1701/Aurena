// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

/// <summary>
///     Published by any subscriber that wants to know whether the editor panel is currently expanded.
///     EditorsHostViewModel responds by re-publishing an EditorPanelExpandedChangedEvent. Needed because
///     the host restores the persisted collapse state silently at startup, so a late-constructed
///     subscriber would otherwise never learn the initial state.
/// </summary>
public sealed record EditorPanelStateRequestedEvent : AppEvent, IIntegrationEvent, IAppCommand;