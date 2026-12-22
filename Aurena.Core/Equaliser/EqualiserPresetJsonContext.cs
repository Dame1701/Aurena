// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Serialization;

namespace Aurena.Core.Equaliser;

// Source-generated (de)serialization for the bundled preset catalog — keeps it trim/AOT-safe, matching
// the JSON source-gen used elsewhere in the solution.
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(EqualiserPreset[]))]
internal sealed partial class EqualiserPresetJsonContext : JsonSerializerContext;