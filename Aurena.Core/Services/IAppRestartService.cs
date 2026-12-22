// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Services;

/// <summary>
///     Restarts the running application: launches a fresh instance and shuts the current one down. Used
///     after a restore is staged, so the swap-on-startup path runs against a clean process. Implemented in
///     the host, which owns the desktop lifetime; the single-instance guard hands off to the new process.
/// </summary>
public interface IAppRestartService
{
    void Restart();
}