// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core;

/// <summary>
///     How far a collection delete reaches on disk. Chosen by the user in the delete confirmation and
///     carried on the delete request to the plugin that owns the collection. Public because it crosses
///     from the shared dialog (Aurena.UI) into the feature plugins that raise the request.
/// </summary>
public enum FileDeletionScope
{
    /// <summary>Library rows only — nothing on disk is touched.</summary>
    None,

    /// <summary>
    ///     Only the files the collection itself owns (its tracks and the metadata written beside them).
    ///     Anything else in the folder — another plugin's media, the user's own files — is left in place,
    ///     and the folder survives unless it is left holding nothing.
    /// </summary>
    OwnedFilesOnly,

    /// <summary>
    ///     The whole folder, whatever it holds. What the user gets when they confirm the warning that the
    ///     folder also holds unrelated files, and the (unwarned) default when the folder holds only ours.
    /// </summary>
    EntireFolder
}
