// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.UI.Editors;

/// <summary>
///     Installs a downloaded skin pack (a <c>.skin</c> ZIP) into the user's skins folder. The pack is
///     unzipped into a temporary directory and structurally validated first; only once it looks like a
///     genuine skin is the existing folder (if any) replaced, so a bad download never damages an installed
///     skin. The seam the Appearance editor drives from a Browse button or a drag-drop; the impl lives in
///     the host alongside <see cref="ISkinService" />.
/// </summary>
public interface ISkinImporter
{
    /// <summary>
    ///     Validates and installs the skin pack at <paramref name="sourceFilePath" />, overwriting an
    ///     existing skin of the same name. Never throws for an invalid pack — the failure is returned so the
    ///     caller can surface it. The installed skin's name is the pack's file name without its extension.
    /// </summary>
    Task<SkinImportResult> ImportAsync(string sourceFilePath);
}

/// <summary>
///     The outcome of a skin import: the installed skin's name on success, or a user-facing reason it was
///     rejected (not a ZIP, no <c>skin.json</c>, a malformed manifest, an unsafe entry path, …).
/// </summary>
public sealed record SkinImportResult(bool Success, string? SkinName, string? ErrorMessage)
{
    public static SkinImportResult Succeeded(string skinName) => new(true, skinName, null);

    public static SkinImportResult Failed(string message) => new(false, null, message);
}