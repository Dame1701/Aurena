// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.UI.Editors;

/// <summary>
///     The LLM-driven features: AudioMuse playlist generation (<see cref="SettingsSectionCategory.Ai" />) and the
///     conversational MCP assistant (<see cref="SettingsSectionCategory.Assistant" />). Both configure a model
///     endpoint, so they sit together.
/// </summary>
public sealed class AiEditorViewModel : SettingsSectionEditorViewModel
{
    // Designer constructor
    internal AiEditorViewModel() : this([])
    {
    }

    internal AiEditorViewModel(IEnumerable<ISettingsSection> sections)
        : base(sections, SettingsSectionCategory.Ai, SettingsSectionCategory.Assistant)
    {
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.Sparkle;
    public override string FriendlyName => "AI";
    public override string EditorName => "Ai";
}