// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Agent.Player.Asap;
using Polycode.NostalgicPlayer.Kit.Interfaces.Agents;

namespace Asap.Tests;

// Stands in for the host's worker factory so the Asap agent's CreateInstance can be exercised without
// booting NostalgicPlayer. The agent only ever asks it for an AsapWorker, which we build over the in-memory
// TestSettingsFactory.
internal sealed class StubAgentWorkerFactory : IAgentWorkerFactory
{
    public T GetWorkerInstance<T>(Guid typeId, params object[] extraArguments) where T : IAgentWorker
        => (T)(IAgentWorker)new AsapWorker(new TestSettingsFactory());
}