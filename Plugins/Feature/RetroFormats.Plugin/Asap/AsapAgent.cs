// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using Polycode.NostalgicPlayer.Kit.Bases;
using Polycode.NostalgicPlayer.Kit.Containers;
using Polycode.NostalgicPlayer.Kit.Interfaces.Agents;

// Uniquely identifies this agent assembly to NostalgicPlayer.
[assembly: Guid("A15E9E7A-C35D-4C84-A289-F9A715080234")]

namespace Polycode.NostalgicPlayer.Agent.Player.Asap;

/// <summary>
///     NostalgicPlayer agent for Atari 8-bit POKEY chiptunes (SAP and the native composer formats — CMC, RMT,
///     MPT, TMC, DLT, FC, ...). Playback is delegated to the vendored ASAP engine (<c>Sf.Asap.ASAP</c>), which
///     emulates the 6502 CPU and the POKEY sound chip and renders finished PCM. The actual work lives in
///     <see cref="AsapWorker" />.
/// </summary>
/// <remarks>
///     The class is named <c>Asap</c> but lives in <c>AsapAgent.cs</c>: the vendored engine occupies
///     <c>asap.cs</c>, and macOS's case-insensitive filesystem would treat <c>Asap.cs</c> as the same file.
/// </remarks>
public sealed class Asap(IAgentWorkerFactory agentWorkerFactory) : AgentBase
{
    private static readonly Guid AsapFormatId = Guid.Parse("3182DF70-44B4-4F26-9420-813A1233196E");

    public override string Name => "ASAP";

    public override string Description => "Plays Atari 8-bit POKEY chiptunes (SAP, CMC, RMT, MPT, TMC, DLT, FC and related formats).";

    public override AgentSupportInfo[] AgentInformation =>
    [
        new("ASAP", "Atari 8-bit POKEY chiptune", AsapFormatId)
    ];

    public override IAgentWorker CreateInstance(Guid typeId) =>
        agentWorkerFactory.GetWorkerInstance<AsapWorker>(typeId);
}