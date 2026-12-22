// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Polycode.NostalgicPlayer.Agent.Player.Ay;

/// <summary>
///     The AY-3-8910 input clock on each host machine, in Hz. It sets the pitch of every tone, noise and
///     envelope period the chip is given, so a tune played at the wrong one is simply out of tune. Shared by
///     both drivers because it is a fact about the hardware, not about a file format.
/// </summary>
internal static class AyChipClocks
{
    public const int Spectrum = 1_773_400;
    public const int Cpc = 1_000_000;
}
