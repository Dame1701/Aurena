// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json.Serialization;

namespace Aurena.Core.Equaliser;

// Source-generated (de)serialization for the bundled preset catalog — keeps it trim/AOT-safe, matching
// the JSON source-gen used elsewhere in the solution.
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(EqualiserPreset[]))]
internal sealed partial class EqualiserPresetJsonContext : JsonSerializerContext;