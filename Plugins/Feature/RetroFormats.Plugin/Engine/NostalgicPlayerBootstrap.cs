// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Kit.Interfaces.Agents;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Engine;

internal static class NostalgicPlayerBootstrap
{
    private static readonly Lock Lock = new();
    private static IAgentWorkerFactory? _agentWorkerFactory;

    /// <summary>
    ///     The factory NostalgicPlayer agents use to create their workers. Available
    ///     once <see cref="Initialize" /> has run.
    /// </summary>
    internal static IAgentWorkerFactory AgentWorkerFactory =>
        _agentWorkerFactory ?? throw new InvalidOperationException(
            $"{nameof(NostalgicPlayerBootstrap)}.{nameof(Initialize)} must be called first.");

    internal static void Initialize(RetroFormatsSettings settings)
    {
        if (_agentWorkerFactory != null)
        {
            return;
        }

        lock (Lock)
        {
            _agentWorkerFactory ??= new AurenaAgentWorkerFactory(new AurenaSidSettingsFactory(settings));
        }
    }
}