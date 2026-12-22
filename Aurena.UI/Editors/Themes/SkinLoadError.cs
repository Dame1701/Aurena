// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.UI.Editors;

/// <summary>
///     Describes why the last skin apply failed, so the Appearance editor can surface it. Populated from
///     <see cref="System.Text.Json.JsonException" /> when a manifest is malformed (carrying the line,
///     position and JSON path of the fault) or from a missing/unreadable manifest.
/// </summary>
public sealed record SkinLoadError(
    string SkinName,
    string Message,
    long? Line,
    long? Position,
    string? JsonPath,
    DateTimeOffset Timestamp);