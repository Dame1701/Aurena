// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Subsonic.Plugin.Events;

// Published by the settings view-model to ask the server for its current state; SubsonicHostedService
// responds by re-publishing a SubsonicServerStateChangedEvent. Domain command — handled within this plugin.
internal sealed record SubsonicServerStateRequestedEvent : AppEvent, IDomainEvent, IAppCommand;