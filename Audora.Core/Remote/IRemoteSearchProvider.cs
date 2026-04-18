// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Remote.Dtos;

namespace Audora.Core.Remote;

public interface IRemoteSearchProvider
{
    string ProviderName { get; }

    Task<IEnumerable<RemoteSearchResult>> SearchAsync(string query, CancellationToken ct = default);
}
