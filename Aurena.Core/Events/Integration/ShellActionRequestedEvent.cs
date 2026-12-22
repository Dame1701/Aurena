// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Shell;

namespace Aurena.Core.Events;

// Raised by the transport when the active shell mode delegates an action (see ShellMode.DelegatesSkipNext):
// the owning plugin, identified by the opaque ModeId, performs it. Keeps the transport decoupled from any
// specific plugin while still letting the mode redefine what a transport button does.
public sealed record ShellActionRequestedEvent(string ModeId, ShellAction Action)
    : AppEvent, IIntegrationEvent, IAppCommand;