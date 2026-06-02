// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Remote.Sse;

internal readonly record struct SseMessage(string EventName, string Json);
