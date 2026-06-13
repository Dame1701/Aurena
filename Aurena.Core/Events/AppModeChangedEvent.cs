// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Enums;
using MessagePack;

namespace Aurena.Core.Events;

[MessagePackObject(true)]
public sealed record AppModeChangedEvent(AppMode Mode) : AppEvent;