// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Serialization;

namespace Albums.Plugin.Albums;

// The retry queue's own source-generated context, so the queue does not reach into the artwork providers' one.
[JsonSerializable(typeof(List<string>))]
internal partial class PendingFolderDeletesJsonContext : JsonSerializerContext;
