// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Core;

public static class AudoraPaths
{
    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Audora");

    public static string DatabasePath { get; } =
        Path.Combine(DataDirectory, "audora-datastore.db");

    // Persistent on-disk search indexes (one subdirectory per Lucene index) so they survive a
    // restart and need not be rebuilt from the whole library on every launch.
    public static string SearchIndexDirectory { get; } =
        Path.Combine(DataDirectory, "search");
}