// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Asap.Tests;

// Locates the committed Atari POKEY fixtures copied alongside the test assembly. These are a few small,
// freely-distributable tunes (from the ASMA archive) kept to the axes that matter — mono vs dual-POKEY
// stereo, single- vs multi-song, and a native composer format (.rmt) alongside the canonical .sap.
// Committing them (rather than gating on a local corpus) is what lets the worker/pipeline tests run
// everywhere, not just on a machine with the full library.
internal static class Fixtures
{

    // A mono POKEY tune (channels == 1): the BufferDirect duplication path (sample copied to L and R).
    public const string Mono = "Web_Master.sap";

    // A dual-POKEY tune (channels == 2): the stereo de-interleave path (frame-major L,R,L,R → two channels).
    public const string Stereo = "Toothed.sap";

    // A tune declaring more than one subsong.
    public const string MultiSong = "Ballistic_Interceptor.sap";

    // A native composer format (Raster Music Tracker), driven through the same agent as .sap.
    public const string NativeRmt = "Chicken_Valley.rmt";
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "TestData");

    public static string Get(string relative) => Path.Combine(Root, relative);

    public static IEnumerable<string> All()
        => Directory.EnumerateFiles(Root, "*.*", SearchOption.AllDirectories)
            .Where(p => p.EndsWith(".sap", StringComparison.OrdinalIgnoreCase)
                        || p.EndsWith(".rmt", StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p, StringComparer.Ordinal);

    public static string Rel(string path) => Path.GetRelativePath(Root, path);
}