// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Extensibility;

namespace RetroFormats.Plugin.Library;

// The retro library's contribution to the first-run tour: a card pointing at the Retro tab, so the host's
// onboarding overlay never names this plugin's feature itself. The anchor key is the tab's PluginName (every
// plugin tab is stamped with its own name); remove this plugin and the step simply isn't in the tour.
internal sealed class RetroOnboardingStep : IOnboardingStep
{
    public int Order => 20;
    public string Title => "Chiptunes and retro music too";
    public string Body => "SID, MOD and other retro formats show up on this tab once they're scanned.";
    public string AnchorKey => "Retro";
}