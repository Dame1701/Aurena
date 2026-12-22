// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.IO.Compression;
using System.Text.Json;
using Aurena.Core.Skins;
using Aurena.UI.Editors;
using Microsoft.Extensions.Logging;

namespace Aurena.Skins;

/// <summary>
///     Installs a <c>.skin</c> ZIP pack into the skins folder, safely: the pack is unzipped into a sibling
///     temp directory (same volume as the skins folder, so the final swap is an atomic rename) and its
///     structure is validated before anything installed is touched. Only once a genuine <c>skin.json</c> is
///     confirmed is any existing folder replaced — a bad download can never leave a half-written skin or
///     damage the one it was overwriting. macOS archive cruft (<c>__MACOSX</c>, <c>.DS_Store</c>,
///     <c>._*</c>) is stripped and entries are guarded against path traversal (zip-slip).
/// </summary>
internal sealed class SkinImporter(string skinsDirectory, string tempRoot, ILogger<SkinImporter> logger) : ISkinImporter
{
    private const string ManifestFileName = "skin.json";

    // The virtual "no skin" entry in the picker — it has no folder, so a pack may not claim the name.
    private const string ReservedDefaultName = "Default";

    // The installed-skins folder, and a same-volume scratch root the pack is unzipped/validated in before it
    // is moved into place. Kept injectable so tests can drive the importer against throwaway directories.

    public Task<SkinImportResult> ImportAsync(string sourceFilePath) =>
        // Unzipping a multi-MB pack is synchronous file work; keep it off the UI thread.
        Task.Run(() => Import(sourceFilePath));

    private SkinImportResult Import(string sourceFilePath)
    {
        if (!File.Exists(sourceFilePath))
        {
            return SkinImportResult.Failed("The skin file could not be found.");
        }

        string? tempDir = null;
        try
        {
            tempDir = Path.Combine(tempRoot, Path.GetRandomFileName());
            Directory.CreateDirectory(tempDir);

            if (!TryExtract(sourceFilePath, tempDir, out var extractError))
            {
                return SkinImportResult.Failed(extractError);
            }

            if (!TryValidate(tempDir, out var validationError))
            {
                return SkinImportResult.Failed(validationError);
            }

            if (!TryDeriveName(sourceFilePath, out var name, out var nameError))
            {
                return SkinImportResult.Failed(nameError);
            }

            Install(tempDir, name);
            tempDir = null; // moved into place — nothing left to clean up.
            logger.LogInformation("Imported skin '{Skin}' from {Source}", name, sourceFilePath);
            return SkinImportResult.Succeeded(name);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to import skin from {Source}", sourceFilePath);
            return SkinImportResult.Failed($"The skin could not be imported: {ex.Message}");
        }
        finally
        {
            if (tempDir is not null)
            {
                TryDeleteDirectory(tempDir);
            }
        }
    }

    // Unzips every real file into tempDir, skipping macOS cruft and rejecting any entry whose resolved path
    // escapes tempDir (a "../" or rooted name — zip-slip). Duplicate entries overwrite, so the last wins.
    private bool TryExtract(string sourceFilePath, string tempDir, out string error)
    {
        ZipArchive archive;
        try
        {
            archive = ZipFile.OpenRead(sourceFilePath);
        }
        catch (InvalidDataException)
        {
            error = "This file is not a valid skin package.";
            return false;
        }

        using (archive)
        {
            var root = Path.GetFullPath(tempDir) + Path.DirectorySeparatorChar;
            foreach (var entry in archive.Entries)
            {
                if (IsMacArtefact(entry.FullName))
                {
                    continue;
                }

                // A directory entry (trailing slash, no content) — created lazily when a file needs it.
                if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
                {
                    continue;
                }

                var destination = Path.GetFullPath(Path.Combine(tempDir, entry.FullName));
                if (!destination.StartsWith(root, StringComparison.Ordinal))
                {
                    error = "The skin package contains an unsafe file path and was rejected.";
                    return false;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                entry.ExtractToFile(destination, true);
            }
        }

        error = string.Empty;
        return true;
    }

    // The resource-fork sidecars and folder-metadata a macOS Finder zip carries: the whole __MACOSX tree, any
    // .DS_Store, and the "._name" AppleDouble files. None belong in an installed skin.
    private static bool IsMacArtefact(string entryPath)
    {
        var segments = entryPath.Split('/', '\\');
        if (segments.Any(s => string.Equals(s, "__MACOSX", StringComparison.Ordinal)))
        {
            return true;
        }

        var leaf = segments[^1];
        return string.Equals(leaf, ".DS_Store", StringComparison.Ordinal) || leaf.StartsWith("._", StringComparison.Ordinal);
    }

    // A genuine pack has a skin.json at its root that parses into a definition; anything else is not a skin.
    private bool TryValidate(string tempDir, out string error)
    {
        var manifestPath = Path.Combine(tempDir, ManifestFileName);
        if (!File.Exists(manifestPath))
        {
            error = "The package is not a skin — it has no skin.json manifest at its root.";
            return false;
        }

        try
        {
            var definition = JsonSerializer.Deserialize(File.ReadAllText(manifestPath), SkinJsonContext.Default.SkinDefinition);
            if (definition is null)
            {
                error = "The skin.json manifest is empty.";
                return false;
            }
        }
        catch (JsonException ex)
        {
            error = $"The skin.json manifest is not valid JSON: {ex.Message}";
            return false;
        }

        error = string.Empty;
        return true;
    }

    // The installed skin's identity is its folder name, taken from the pack's file name (Anime.skin → Anime).
    // Strip any characters the filesystem forbids; reject an empty result or the reserved "Default".
    private static bool TryDeriveName(string sourceFilePath, out string name, out string error)
    {
        var raw = Path.GetFileNameWithoutExtension(sourceFilePath);
        var cleaned = new string(raw.Where(c => !Path.GetInvalidFileNameChars().Contains(c)).ToArray()).Trim();

        if (string.IsNullOrEmpty(cleaned))
        {
            name = string.Empty;
            error = "A skin name could not be derived from the file name.";
            return false;
        }

        if (string.Equals(cleaned, ReservedDefaultName, StringComparison.OrdinalIgnoreCase))
        {
            name = string.Empty;
            error = $"'{ReservedDefaultName}' is a reserved name; rename the skin file before importing.";
            return false;
        }

        name = cleaned;
        error = string.Empty;
        return true;
    }

    // Atomic swap: move any existing folder aside, rename the validated temp folder into place, then delete
    // the old one. A failure mid-move restores the previous folder, so the installed skin is never lost.
    private void Install(string tempDir, string name)
    {
        Directory.CreateDirectory(skinsDirectory);
        var destination = Path.Combine(skinsDirectory, name);

        string? backup = null;
        if (Directory.Exists(destination))
        {
            backup = destination + ".bak-" + Path.GetRandomFileName();
            Directory.Move(destination, backup);
        }

        try
        {
            Directory.Move(tempDir, destination);
        }
        catch
        {
            if (backup is not null && !Directory.Exists(destination))
            {
                Directory.Move(backup, destination);
            }

            throw;
        }

        if (backup is not null)
        {
            TryDeleteDirectory(backup);
        }
    }

    private void TryDeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to clean up skin import directory {Directory}", directory);
        }
    }
}