// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Runtime.InteropServices;
using Polycode.NostalgicPlayer.Kit.Bases;
using Polycode.NostalgicPlayer.Kit.Containers;
using Polycode.NostalgicPlayer.Kit.Interfaces;
using Polycode.NostalgicPlayer.Kit.Utility.Interfaces;

// Uniquely identifies this agent assembly to NostalgicPlayer.
[assembly: Guid("DA1838D8-E833-4CA7-86E6-CD18F356E7E0")]

namespace Polycode.NostalgicPlayer.Agent.Player.Ay;

/// <summary>
/// NostalgicPlayer agent for the <c>.ay</c> (ZXAY/EMUL) format — ZX Spectrum and Amstrad CPC AY-3-8910
/// chiptunes, played by running the tune's embedded Z80 code and emulating the AY chip (plus the Spectrum
/// 1-bit beeper). The actual work lives in <see cref="AyWorker"/>.
/// </summary>
public sealed class Ay(IAgentWorkerFactory agentWorkerFactory) : AgentBase
{
    private static readonly Guid AyFormatId = Guid.Parse("64E0D77F-FA02-4202-9A4C-FACEACA6C324");

    public override string Name => "AY";

    public override string Description => "Plays .ay chiptunes ripped from ZX Spectrum and Amstrad CPC games and demos (AY-3-8910 / YM2149).";

    public override AgentSupportInfo[] AgentInformation =>
    [
        new("AY", "ZX Spectrum / Amstrad CPC AY chiptune", AyFormatId),
    ];

    public override IAgentWorker CreateInstance(Guid typeId) =>
        agentWorkerFactory.GetWorkerInstance<AyWorker>(typeId);
}