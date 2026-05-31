// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json.Serialization;
using AudioTransformation.Plugin.Encoding.Formats.Aac;
using AudioTransformation.Plugin.Encoding.Formats.Flac;
using AudioTransformation.Plugin.Encoding.Formats.Mp3;
using AudioTransformation.Plugin.Encoding.Formats.Ogg;

namespace AudioTransformation.Plugin.Encoding.Formats;

[JsonSerializable(typeof(AacProfileSettings))]
[JsonSerializable(typeof(FlacProfileSettings))]
[JsonSerializable(typeof(Mp3ProfileSettings))]
[JsonSerializable(typeof(OggProfileSettings))]
internal partial class EncodingJsonContext : JsonSerializerContext;
