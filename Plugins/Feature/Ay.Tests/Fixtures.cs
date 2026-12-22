// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Ay.Tests;

// Locates the committed .ay fixtures copied alongside the test assembly. These are freely-distributed
// tunes kept small and few, covering the axes that matter: beeper, AY, digitune, multi-song, and both
// machines (Spectrum / CPC). Retargeting the tests here is what makes them run everywhere, not just on
// a machine with the full local library.
internal static class Fixtures
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "TestData");

    public static IEnumerable<string> All()
        => Directory.EnumerateFiles(Root, "*.ay", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Root, "*.AY", SearchOption.AllDirectories))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => p, StringComparer.Ordinal);

    // The .psg register dumps, kept apart from All() because they are a different format entirely — the AY
    // loader/driver tests sweep .ay files and would reject these.
    public static IEnumerable<string> AllPsg()
        => Directory.EnumerateFiles(Root, "*.psg", SearchOption.AllDirectories)
            .OrderBy(p => p, StringComparer.Ordinal);

    public static IEnumerable<string> InCategory(string category)
        => All().Where(p => Path.GetRelativePath(Root, p)
            .Replace('\\', '/')
            .StartsWith(category + "/", StringComparison.OrdinalIgnoreCase));

    public static string Get(string relative) => Path.Combine(Root, relative);

    public static string Rel(string path) => Path.GetRelativePath(Root, path);
}