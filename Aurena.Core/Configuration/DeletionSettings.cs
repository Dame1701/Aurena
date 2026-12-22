// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Configuration;

// User control for how deleting library content behaves. The live singleton is read by FileRemover to decide,
// per delete, whether to route the path to the OS trash/recycle bin or delete it permanently; kept current by
// DeletionSettingsCoordinator on the bus lane and persisted through SettingsPersistenceService, broadcast as
// DeletionSettingsChangedEvent. Defaults to on — the safe choice, so a mistaken delete is recoverable.
public class DeletionSettings
{
    public const string SectionName = "Deletion";

    /// <summary>
    ///     When true (the default), deleting an album's files or a podcast's downloads moves them to the OS
    ///     Trash / Recycle Bin instead of erasing them, so the delete can be undone from the file manager.
    /// </summary>
    public bool MoveDeletedFilesToTrash { get; set; } = true;
}