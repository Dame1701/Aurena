// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core;

/// <summary>
///     The one-off clean-up for libraries written before pool-relative paths were always stored with '/'.
///     Windows installs stored them with '\', so a rescan, which computes the '/' form, would not find the
///     existing rows and would add every track again. Migrations in each plugin call this for the columns they own.
/// </summary>
public static class StoredPathSeparators
{
    public const string ForceSwitch = "Aurena.NormaliseStoredPathSeparators";

    // Only Windows ever wrote '\' as a separator. On other systems a '\' in a stored path is part of a file
    // name, and rewriting it would point the row at a file that does not exist.
    public static bool AppliesToThisMachine =>
        OperatingSystem.IsWindows() || (AppContext.TryGetSwitch(ForceSwitch, out var forced) && forced);

    // Leaves a value alone when it is an absolute path (drive letter, UNC or rooted), which is kept as given
    // for tracks outside any pool and which Windows accepts with either separator.
    public static string NormaliseSql(string table, string column)
        => $"UPDATE \"{table}\" SET \"{column}\" = replace(\"{column}\", '\\', '/') " +
           $"WHERE \"{column}\" LIKE '%\\%' AND \"{column}\" NOT LIKE '_:%' " +
           $"AND \"{column}\" NOT LIKE '\\\\%' AND \"{column}\" NOT LIKE '/%';";
}
