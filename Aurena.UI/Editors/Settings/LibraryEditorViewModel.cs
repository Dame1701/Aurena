// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.UI.Editors;

/// <summary>
///     Your collection's own housekeeping: media scanning, search-index rebuild and database backups (the pinned
///     panel), plus any contributed <see cref="SettingsSectionCategory.Library" /> sections (e.g. track
///     identification). This is the landing settings editor.
/// </summary>
public sealed class LibraryEditorViewModel : SettingsSectionEditorViewModel
{
    // Designer constructor
    internal LibraryEditorViewModel() : this(
        new IndexingSettingsViewModel(),
        new MediaScanSettingsViewModel(),
        new BackupSettingsViewModel(),
        new DeletionSettingsViewModel(),
        new LogsSettingsViewModel(),
        [])
    {
    }

    internal LibraryEditorViewModel(
        IndexingSettingsViewModel indexing,
        MediaScanSettingsViewModel mediaScan,
        BackupSettingsViewModel backup,
        DeletionSettingsViewModel deletion,
        LogsSettingsViewModel logs,
        IEnumerable<ISettingsSection> sections)
        : base(sections, SettingsSectionCategory.Library)
    {
        Indexing = indexing;
        MediaScan = mediaScan;
        Backup = backup;
        Deletion = deletion;
        Logs = logs;
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.Books;
    public override string FriendlyName => "Library";
    // Stable key for tab lookup and persisted last-selected-tab — kept as the old "Settings" editor's key so a
    // restored last-tab still resolves after the General Settings split.
    public override string EditorName => "Settings";

    // Unlike its category-only siblings this editor owns content of its own (the pinned panel below), so it
    // stands whether or not a plugin contributes a Library section.
    public override bool HasContent => true;

    // The pinned "Library" panel: media scanning + search-index maintenance + database backups, shown first.
    internal IndexingSettingsViewModel Indexing { get; }
    internal MediaScanSettingsViewModel MediaScan { get; }
    internal BackupSettingsViewModel Backup { get; }
    internal DeletionSettingsViewModel Deletion { get; }
    internal LogsSettingsViewModel Logs { get; }
}