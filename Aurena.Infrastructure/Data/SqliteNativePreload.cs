// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Aurena.Infrastructure.Data;

// Works around a SQLite symbol collision that segfaults the process on Linux.
//
// Another in-process native library (observed: the NVIDIA GL driver's shader cache, and some GIO
// modules) loads the SYSTEM libsqlite3.so.0 early, into the global symbol scope. Aurena's bundled
// libe_sqlite3.so (used by EF Core / Microsoft.Data.Sqlite) exports the same SQLite symbols, and its
// own internal calls go through the GOT — so they get interposed by the system library's versions.
// Mixing two SQLite builds' internals crashes (a DB INSERT lands on a bad pointer).
//
// Loading libe_sqlite3.so ourselves with RTLD_DEEPBIND makes it resolve its own symbols first,
// cancelling the interposition. This must run BEFORE SQLitePCLRaw first opens the database, so it is
// a module initializer on the Infrastructure assembly (loaded during service registration, well
// before any DbContext is used). Best-effort: any failure is swallowed so startup is never blocked.
internal static class SqliteNativePreload
{
    private const int RtldNow = 0x0002;
    private const int RtldGlobal = 0x0100;
    private const int RtldDeepBind = 0x0008;

    // CA2255 warns that a module initializer in a library surprises its consumers by running work they
    // never asked for. That is precisely the point here: the preload must beat SQLitePCLRaw to the first
    // native load, and no consumer can be relied on to call it early enough. Deliberate, and documented above.
#pragma warning disable CA2255
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Initialize()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        try
        {
            foreach (var candidate in CandidatePaths())
            {
                if (File.Exists(candidate) && dlopen(candidate, RtldNow | RtldGlobal | RtldDeepBind) != IntPtr.Zero)
                {
                    return;
                }
            }

            // Last resort: let the loader find it by soname on the native search path.
            dlopen("libe_sqlite3.so", RtldNow | RtldGlobal | RtldDeepBind);
        }
        catch
        {
            // If libdl isn't where we expect, fall through — the app still runs and only hits the
            // collision if the system SQLite is also present.
        }
    }

    private static IEnumerable<string> CandidatePaths()
    {
        var baseDir = AppContext.BaseDirectory;
        yield return Path.Combine(baseDir, "libe_sqlite3.so");
        yield return Path.Combine(baseDir, "runtimes", "linux-x64", "native", "libe_sqlite3.so");
    }

    [DllImport("libdl.so.2")]
    private static extern IntPtr dlopen([MarshalAs(UnmanagedType.LPUTF8Str)] string filename, int flags);
}