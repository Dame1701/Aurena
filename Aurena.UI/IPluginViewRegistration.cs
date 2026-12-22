// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Controls.Templates;

namespace Aurena.UI;

// The optional UI half of the plugin contract: a plugin that contributes views implements this in
// addition to IPluginRegistration. Kept separate from the service contract so the service half stays
// free of Avalonia and a headless host need never load this interface.
public interface IPluginViewRegistration
{
    void RegisterDataTemplates(DataTemplates globalDataTemplates);
}