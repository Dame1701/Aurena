// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Remote.Dtos;

namespace Aurena.Core.Remote;

public interface IRemoteSearchProvider
{
    string ProviderName { get; }

    Task<IEnumerable<RemoteSearchResult>> SearchAsync(string query, CancellationToken ct = default);
}