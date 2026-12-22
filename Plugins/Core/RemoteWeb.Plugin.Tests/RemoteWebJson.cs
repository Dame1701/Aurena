// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;

namespace RemoteWeb.Plugin.Tests;

// The SSE payloads are serialized camelCase (the Angular client's convention), so tests deserialize
// case-insensitively — mirroring how the web client reads them.
internal static class RemoteWebJson
{
    public static readonly JsonSerializerOptions CaseInsensitive = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static T Deserialize<T>(string json)
        => JsonSerializer.Deserialize<T>(json, CaseInsensitive)!;
}