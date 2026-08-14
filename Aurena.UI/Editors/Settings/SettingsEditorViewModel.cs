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
        new IndexingSettingsViewModel(),
        new MediaScanSettingsViewModel(),
        new BackupSettingsViewModel(),
        [])
    {
    }

    internal SettingsEditorViewModel(
        IndexingSettingsViewModel indexing,
        MediaScanSettingsViewModel mediaScan,
        BackupSettingsViewModel backup,
        IEnumerable<ISettingsSection> sections)
    {
        Indexing = indexing;
        MediaScan = mediaScan;
        Backup = backup;

        // Every contributed section (host-owned and plugin) declares its own category; the host orders them
        // by that — the enum's declared order is the group order — then by type name for a stable tie-break,
        // without naming any plugin. The "Library" panel above the list is pinned: it's the collection itself,
        // so it always leads.
        Sections = sections
            .OrderBy(s => s.Category)
            .ThenBy(s => s.GetType().Name, StringComparer.Ordinal)
            .ToArray();
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.GearSix;
    public override string FriendlyName => "General Settings";
    // Stable key for tab lookup and persisted last-selected-tab; unchanged by the display rename.
    public override string EditorName => "Settings";

    // The pinned "Library" panel: media scanning + search-index maintenance + database backups, shown first.
    internal IndexingSettingsViewModel Indexing { get; }
    internal MediaScanSettingsViewModel MediaScan { get; }
    internal BackupSettingsViewModel Backup { get; }

    // The contributed sections, category-sorted, rendered one after another below the Library panel.
    internal IReadOnlyList<ISettingsSection> Sections { get; }

    public override Task InitialiseAsync()
    {
        foreach (var section in Sections)
        {
            section.Initialise();
        }

        return Task.CompletedTask;
    }
}