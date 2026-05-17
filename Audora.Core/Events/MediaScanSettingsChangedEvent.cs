// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Events;

[MessagePackObject(true)]
public sealed record MediaScanSettingsChangedEvent(
    string ApiKey,
    double MinimumConfidence) : AppEvent;
