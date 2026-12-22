// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Shell;

namespace Aurena.Core.Events;

// Announces that the active shell mode changed (or its capabilities updated). Published by the host when
// the selected plugin changes, and re-published by a mode-owning plugin when its capabilities change
// (e.g. a queue gaining/losing a next item). A null Mode is the standard player shell.
public sealed record ShellModeChangedEvent(ShellMode? Mode) : AppEvent, IIntegrationEvent;