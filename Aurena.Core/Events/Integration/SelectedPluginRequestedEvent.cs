// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

/// <summary>
///     Published by any subscriber that wants to know which media tab is currently in front.
///     MediaPluginsHostViewModel responds by re-publishing a SelectedPluginChangedEvent.
/// </summary>
public sealed record SelectedPluginRequestedEvent : AppEvent, IIntegrationEvent, IAppCommand;