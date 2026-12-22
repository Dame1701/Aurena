// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;

namespace Aurena.UI.Common;

/// <summary>
///     Runs a deliberate fire-and-forget task, logging any fault so it can't vanish as an unobserved-task
///     exception. For the "launch and don't await" sites — a ctor-driven load, a bus handler kicking off a
///     reload — whose worker has no try/catch of its own: a throw there would otherwise be swallowed silently.
///     Public because the callers live in other assemblies (the host's hub view models, the feature plugins'
///     list view models), not in Aurena.UI itself.
/// </summary>
public static class FireAndForget
{
    public static void Run(Func<Task> work, ILogger logger, [CallerMemberName] string caller = "")
    {
        _ = Execute(work, logger, caller);

        static async Task Execute(Func<Task> work, ILogger logger, string caller)
        {
            try
            {
                await work();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Fire-and-forget task from {Caller} failed", caller);
            }
        }
    }
}