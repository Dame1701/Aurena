// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Extensibility;

namespace Albums.Plugin.Albums;

// The album library's contribution to the first-run tour: a card pointing at the Albums tab, so the host's
// onboarding overlay never names this plugin's feature itself. The anchor key is the tab's PluginName (every
// plugin tab is stamped with its own name); remove this plugin and the step simply isn't in the tour.
internal sealed class AlbumsOnboardingStep : IOnboardingStep
{
    public int Order => 10;
    public string Title => "Your albums live here";
    public string Body => "Once your music finishes scanning, your albums appear on this tab.";
    public string AnchorKey => AlbumsTab.Name;
}