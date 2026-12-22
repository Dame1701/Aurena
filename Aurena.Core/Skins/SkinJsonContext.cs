// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Serialization;

namespace Aurena.Core.Skins;

// Source-generated (de)serialization for user skin files — keeps it trim/AOT-safe, matching the JSON
// source-gen used elsewhere in the solution. Consumed by the host's skin service.
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(SkinDefinition))]
public sealed partial class SkinJsonContext : JsonSerializerContext;