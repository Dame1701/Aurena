// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace RemoteWeb.Plugin.Sse;

internal readonly record struct SseMessage(string EventName, string Json);