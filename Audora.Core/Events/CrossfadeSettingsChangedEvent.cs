// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Events;

[MessagePackObject(keyAsPropertyName: true)]
public sealed record CrossfadeSettingsChangedEvent(bool Enabled, int DurationSeconds) : AppEvent;
