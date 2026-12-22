// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Serialization;
using AudioTransformation.Plugin.Encoding.Formats.Aac;
using AudioTransformation.Plugin.Encoding.Formats.Aiff;
using AudioTransformation.Plugin.Encoding.Formats.Flac;
using AudioTransformation.Plugin.Encoding.Formats.Mp3;
using AudioTransformation.Plugin.Encoding.Formats.Ogg;
using AudioTransformation.Plugin.Encoding.Formats.Opus;
using AudioTransformation.Plugin.Encoding.Formats.WavPack;

namespace AudioTransformation.Plugin.Encoding.Formats;

[JsonSerializable(typeof(AacProfileSettings))]
[JsonSerializable(typeof(AiffProfileSettings))]
[JsonSerializable(typeof(FlacProfileSettings))]
[JsonSerializable(typeof(Mp3ProfileSettings))]
[JsonSerializable(typeof(OggProfileSettings))]
[JsonSerializable(typeof(OpusProfileSettings))]
[JsonSerializable(typeof(WavPackProfileSettings))]
internal partial class EncodingJsonContext : JsonSerializerContext;