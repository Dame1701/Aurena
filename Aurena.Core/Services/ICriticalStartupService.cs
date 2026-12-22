// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Services;

/// <summary>
///     Marks a hosted service whose <c>StartAsync</c> failure must abort startup rather than be logged
///     and skipped. Use it for work the rest of the app cannot run correctly without — chiefly database
///     schema migration. A service without this marker is treated as optional: its failure is logged and
///     startup continues in a degraded state.
/// </summary>
public interface ICriticalStartupService;