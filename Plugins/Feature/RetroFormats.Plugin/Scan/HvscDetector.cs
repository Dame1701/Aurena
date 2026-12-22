// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace RetroFormats.Plugin.Scan;

// Finds a High Voltage SID Collection (HVSC) among the scanned pools by its fixed internal layout: a
// base directory whose DOCUMENTS/ folder holds Songlengths.md5. That file is the marker the SID
// song-length reader resolves against, and nothing but an HVSC ships that layout. Returns the base
// directory (the value HvscPath wants), or null when no scanned pool holds one.
//
// The search is depth-agnostic on purpose. Probing only the pool root and a C64Music/ child missed the
// increasingly common case of one consolidated pool ("Music/") holding albums and retro alike, with the
// collection several levels down (Music/Retro/HVSC/C64Music) — the collection then went undetected,
// HvscPath stayed empty, and every SID was scanned with no song length, which silently excluded all of
// them from deep loudness analysis. Instead of guessing a depth, this asks the file system for DOCUMENTS
// folders anywhere beneath the root in one filtered enumeration, then keeps the ones that actually hold
// the database. Matching is case-insensitive so a collection copied through a case-folding file system
// still resolves.
internal static class HvscDetector
{
    // The song-length database's folder and file name, relative to the HVSC base. The database's presence
    // alone identifies the base: Songlengths.md5 is hash-keyed, so it is the one file the reader always needs.
    private const string DocumentsDirectory = "DOCUMENTS";
    private const string MarkerFileName = "Songlengths.md5";

    public static string? Detect(IEnumerable<MediaPool> pools)
    {
        foreach (var pool in pools)
        {
            var root = pool.RootPath;
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            {
                continue;
            }

            if (FindBaseIn(root) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    // A directory is an HVSC base iff DOCUMENTS/Songlengths.md5 sits directly beneath it. Also used to
    // tell whether an already-configured HvscPath still points at a live collection.
    public static bool IsHvscBase(string directory)
        => Directory.Exists(directory)
           && MatchesIn(directory, DocumentsDirectory, Directory.EnumerateDirectories)
               .Any(HoldsTheDatabase);

    // The collection inside one pool, or null. The root itself is probed first (the pool-is-the-collection
    // case) before the walk, so the common layout costs a couple of probes and never enumerates the tree.
    private static string? FindBaseIn(string root)
    {
        if (IsHvscBase(root))
        {
            return root;
        }

        // Shallowest wins, so a pool holding a live collection and an archived copy resolves to the live one
        // rather than to whichever the file system happened to yield first. Enumeration order is not
        // depth-ordered, so this compares rather than taking the first hit.
        string? shallowest = null;
        var shallowestDepth = int.MaxValue;

        foreach (var documents in MatchesIn(root, DocumentsDirectory, EnumerateRecursively))
        {
            if (!HoldsTheDatabase(documents) || Path.GetDirectoryName(documents) is not { } baseDirectory)
            {
                continue;
            }

            var depth = baseDirectory.Count(c => c == Path.DirectorySeparatorChar);
            if (depth < shallowestDepth)
            {
                shallowest = baseDirectory;
                shallowestDepth = depth;
            }
        }

        return shallowest;
    }

    private static bool HoldsTheDatabase(string documentsDirectory)
        => MatchesIn(documentsDirectory, MarkerFileName, Directory.EnumerateFiles).Any();

    // One name-filtered enumeration, letting the file system do the matching. Inaccessible subtrees are
    // skipped rather than throwing (a music pool routinely spans mounts), and reparse points are not
    // followed, so a symlink pointing back up the tree can't send the walk round in circles.
    private static IEnumerable<string> MatchesIn(
        string directory, string pattern, Func<string, string, EnumerationOptions, IEnumerable<string>> enumerate)
    {
        try
        {
            return enumerate(directory, pattern, new EnumerationOptions
            {
                MatchCasing = MatchCasing.CaseInsensitive,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static IEnumerable<string> EnumerateRecursively(
        string directory, string pattern, EnumerationOptions options)
    {
        options.RecurseSubdirectories = true;
        return Directory.EnumerateDirectories(directory, pattern, options);
    }
}