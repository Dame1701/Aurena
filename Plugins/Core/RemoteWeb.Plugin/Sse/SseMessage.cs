// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace RemoteWeb.Plugin.Sse;

internal readonly record struct SseMessage(string EventName, string Json);