// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Editors.Settings;
using Aurena.UI.Extensions;
using Avalonia.Controls.Templates;

namespace Aurena.UI.Editors;

/// <summary>
///     Registers the host-owned settings sections (AudioMuse, SMTP) into the global
///     <see cref="DataTemplates" /> so they render through the same view-model → view path as the
///     plugin-contributed sections, and can therefore be interleaved with them in one category-sorted list.
///     Lives in Aurena.UI because those section view-models are <c>internal</c> here — the host calls this at
///     startup, exactly as each plugin registers its own section's template from inside its own assembly.
/// </summary>
public static class HostSettingsSectionTemplates
{
    public static DataTemplates RegisterHostSettingsSections(this DataTemplates dataTemplates)
    {
        dataTemplates.RegisterTemplate(typeof(AudioMuseSettingsViewModel), typeof(AudioMuseSettingsView));
        dataTemplates.RegisterTemplate(typeof(SmtpSettingsViewModel), typeof(SmtpSettingsView));
        return dataTemplates;
    }
}