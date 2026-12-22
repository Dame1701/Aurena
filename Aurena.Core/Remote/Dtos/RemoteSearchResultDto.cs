// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Platforms;

namespace Aurena.Core.Remote.Dtos;

public record RemoteSearchResult(
    string Id,
    string Type,
    string Title,
    string? Artist,
    string? Subtitle,
    string? CollectionId = null,
    // The machine a retro track targets, so the assistant can disambiguate same-title versions across
    // computers (Spectrum vs Amstrad AY, C64 SID). Null for every non-retro result.
    ComputerPlatform? Platform = null,
    // The library/provider this result came from ("Albums", "Subsonic", "Retro", …), so the assistant can
    // disambiguate a title that exists in several sources. Stamped centrally at aggregation from the owning
    // IRemoteSearchProvider.ProviderName; null until then.
    string? Source = null);