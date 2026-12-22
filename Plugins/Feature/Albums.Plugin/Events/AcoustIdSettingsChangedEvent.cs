// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Albums.Plugin.Events;

internal sealed record AcoustIdSettingsChangedEvent(
    string ApiKey,
    double MinimumConfidence) : AppEvent, IDomainEvent;