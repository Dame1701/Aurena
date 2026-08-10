// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Albums.Plugin.Events;

internal sealed record MediaScanSettingsChangedEvent(
    string ApiKey,
    double MinimumConfidence) : AppEvent, IDomainEvent;