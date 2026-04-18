// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Core.Remote;

public interface IRemoteSearchProvider
{
    string ProviderName { get; }

    Task<IEnumerable<RemoteSearchResult>> SearchAsync(string query, CancellationToken ct = default);
}

public record RemoteSearchResult(
    string Id,
    string Type,
    string Title,
    string? Artist,
    string? Subtitle);
