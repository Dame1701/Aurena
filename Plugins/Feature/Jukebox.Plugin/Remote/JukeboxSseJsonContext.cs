// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Serialization;
using Jukebox.Plugin.Jukebox;

namespace Jukebox.Plugin.Remote;

// The plugin serializes its own SSE payloads with its own source-gen context, so it never reaches into
// the remote server's serialization internals (which would couple a feature plugin to a core plugin).
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(JukeboxState))]
internal partial class JukeboxSseJsonContext : JsonSerializerContext;