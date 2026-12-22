// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

/// <summary>
///     Asks the host's editor panel to open (select + expand) the editor with the given
///     <see cref="EditorName" /> — e.g. a plugin's empty state pointing the user at the
///     Media Pools editor so they can create a pool. The host owns the panel and is the
///     single intended handler, hence a cross-assembly command.
/// </summary>
public sealed record OpenEditorRequestedEvent(string EditorName) : AppEvent, IIntegrationEvent, IAppCommand;