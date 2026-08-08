// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.UI.Editors;

public class SettingsEditorViewModel : EditorViewModel
{
    // Designer constructor
    internal SettingsEditorViewModel() : this(
        new AudioMuseSettingsViewModel(),
        new SmtpSettingsViewModel(),
        new IndexingSettingsViewModel(),
        new MediaScanSettingsViewModel(),
        [])
    {
    }

    internal SettingsEditorViewModel(
        AudioMuseSettingsViewModel audioMuse,
        SmtpSettingsViewModel smtp,
        IndexingSettingsViewModel indexing,
        MediaScanSettingsViewModel mediaScan,
        IEnumerable<ISettingsSection> pluginSections)
    {
        AudioMuse = audioMuse;
        Smtp = smtp;
        Indexing = indexing;
        MediaScan = mediaScan;
        PluginSections = pluginSections.ToArray();
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.GearSix;
    public override string FriendlyName => "Settings";
    public override string EditorName => "Settings";

    internal AudioMuseSettingsViewModel AudioMuse { get; }
    internal SmtpSettingsViewModel Smtp { get; }
    internal IndexingSettingsViewModel Indexing { get; }
    internal MediaScanSettingsViewModel MediaScan { get; }
    internal IReadOnlyList<ISettingsSection> PluginSections { get; }

    public override Task InitialiseAsync()
    {
        AudioMuse.Initialise();
        Smtp.Initialise();
        foreach (var section in PluginSections)
        {
            section.Initialise();
        }

        return Task.CompletedTask;
    }
}