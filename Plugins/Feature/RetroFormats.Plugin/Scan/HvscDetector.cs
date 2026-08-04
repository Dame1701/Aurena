// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Models;

namespace RetroFormats.Plugin.Scan;

// Finds a High Voltage SID Collection (HVSC) among the scanned pools by its fixed internal layout: a
// base directory whose DOCUMENTS/ folder holds Songlengths.md5. That file is the marker the SID
// song-length reader resolves against, and nothing but an HVSC ships that layout — so detection is a
// couple of File.Exists probes per pool, not a tree walk. Returns the base directory (the value
// HvscPath wants), or null when no scanned pool looks like an HVSC.
internal static class HvscDetector
{
    // The song-length database, relative to the HVSC base. Its presence alone identifies the base:
    // Songlengths.md5 is hash-keyed, so it is the one file the length reader always needs.
    private static readonly string MarkerRelativePath = Path.Combine("DOCUMENTS", "Songlengths.md5");

    // An unzipped HVSC is sometimes nested under a C64Music/ wrapper, so probe the pool root and that
    // one child — no deeper, to keep detection O(pools) rather than a directory walk.
    private const string WrapperDirectory = "C64Music";

    public static string? Detect(IEnumerable<MediaPool> pools)
    {
        foreach (var pool in pools)
        {
            var root = pool.RootPath;
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            {
                continue;
            }

            if (IsHvscBase(root))
            {
                return root;
            }

            var wrapper = Path.Combine(root, WrapperDirectory);
            if (IsHvscBase(wrapper))
            {
                return wrapper;
            }
        }

        return null;
    }

    // A directory is an HVSC base iff DOCUMENTS/Songlengths.md5 sits directly beneath it. Also used to
    // tell whether an already-configured HvscPath still points at a live collection.
    public static bool IsHvscBase(string directory)
        => File.Exists(Path.Combine(directory, MarkerRelativePath));
}
