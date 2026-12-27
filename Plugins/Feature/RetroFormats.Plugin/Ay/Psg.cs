// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Kit.Bases;
using Polycode.NostalgicPlayer.Kit.Containers;
using Polycode.NostalgicPlayer.Kit.Interfaces.Agents;

namespace Polycode.NostalgicPlayer.Agent.Player.Ay;

/// <summary>
///     NostalgicPlayer agent for the <c>.psg</c> format — a recording of everything a ZX Spectrum tune wrote to
///     its AY-3-8910, frame by frame, played back into the same chip emulation the <c>.ay</c> agent uses. The
///     actual work lives in <see cref="PsgWorker" />.
/// </summary>
/// <remarks>
///     It lives in the AY assembly because the two formats are the same chip reached two ways: <c>.ay</c> runs
///     Z80 code to produce register writes, <c>.psg</c> replays writes already captured. Everything from the
///     registers onwards — the ayumi core, the output mix, the chip clock — is shared.
/// </remarks>
public sealed class Psg(IAgentWorkerFactory agentWorkerFactory) : AgentBase
{
    private static readonly Guid PsgFormatId = Guid.Parse("37CA767C-5B74-4BB9-84BD-167C76BD81AD");

    public override string Name => "PSG";

    public override string Description => "Plays .psg AY register dumps recorded from ZX Spectrum tunes (AY-3-8910 / YM2149).";

    public override AgentSupportInfo[] AgentInformation =>
    [
        new("PSG", "ZX Spectrum AY register dump", PsgFormatId)
    ];

    public override IAgentWorker CreateInstance(Guid typeId) =>
        agentWorkerFactory.GetWorkerInstance<PsgWorker>(typeId);
}
