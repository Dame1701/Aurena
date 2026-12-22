// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Serialization;

namespace Aurena.Infrastructure.Security;

// Source-generated (de)serialization for the vault map, keeping it trim/AOT-safe like the other JSON in
// the solution. The shape is deliberately the plainest thing that survives a version change: a flat
// key -> secret map, so a build that knows nothing of a key still round-trips it rather than dropping it.
[JsonSerializable(typeof(Dictionary<string, string>))]
internal sealed partial class SecretVaultJsonContext : JsonSerializerContext;