// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Remote.Dtos;

namespace Aurena.Core.Remote;

public interface IRemoteSearchProvider
{
    string ProviderName { get; }

    Task<IEnumerable<RemoteSearchResult>> SearchAsync(string query, CancellationToken ct = default);
}