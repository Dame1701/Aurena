// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Metadata;

/// <summary>
///     MusicBrainz could not be asked (network error, server error, unreadable reply). Distinct from "asked
///     and there is no such record", so a transient failure is never remembered as a definitive miss.
/// </summary>
internal sealed class MusicBrainzUnavailableException(string message, Exception innerException)
    : Exception(message, innerException);
