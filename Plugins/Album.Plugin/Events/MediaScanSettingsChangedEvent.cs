// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using MessagePack;

namespace Album.Plugin.Events;

[MessagePackObject(true)]
public sealed record MediaScanSettingsChangedEvent(
    string ApiKey,
    double MinimumConfidence) : AppEvent;
