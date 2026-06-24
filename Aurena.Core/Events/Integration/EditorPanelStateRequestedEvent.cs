// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------


namespace Aurena.Core.Events;

/// <summary>
///     Published by any subscriber that wants to know whether the editor panel is currently expanded.
///     EditorsHostViewModel responds by re-publishing an EditorPanelExpandedChangedEvent. Needed because
///     the host restores the persisted collapse state silently at startup, so a late-constructed
///     subscriber would otherwise never learn the initial state.
/// </summary>
public sealed record EditorPanelStateRequestedEvent : AppEvent, IIntegrationEvent, IAppCommand;
