// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reflection;
using System.Runtime.InteropServices;

namespace Aurena.Audio.GStreamer.Native;

// Maps the logical library names GstApi imports to each OS's file names, and finds them.
//
// The loader's default search is tried first on purpose: the old gstreamer-sharp binding loads GStreamer by
// leaf name, and both bindings must land on the same copy of libgstreamer in one process -- two copies means
// two registries and two sets of type ids. The fallbacks cover a launch where nothing put GStreamer on the
// search path: the bundled runtime (macOS framework, Windows zip), then the usual install locations.
internal static class GstLibraries
{
    public const string Gstreamer = "gstreamer-1.0";
    public const string GObject = "gobject-2.0";
    public const string GLibName = "glib-2.0";
    public const string App = "gstapp-1.0";
    public const string PbUtils = "gstpbutils-1.0";

    private static readonly string[] Names = [Gstreamer, GObject, GLibName, App, PbUtils];

    public static void Register(Assembly assembly) => NativeLibrary.SetDllImportResolver(assembly, Resolve);

    private static nint Resolve(string name, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (Array.IndexOf(Names, name) < 0)
        {
            return 0;
        }

        var file = FileName(name);
        if (NativeLibrary.TryLoad(file, assembly, searchPath, out var handle))
        {
            return handle;
        }

        foreach (var directory in FallbackDirectories())
        {
            if (NativeLibrary.TryLoad(Path.Combine(directory, file), out handle))
            {
                return handle;
            }
        }

        // Zero hands the name back to the runtime, whose DllNotFoundException names the library.
        return 0;
    }

    internal static string FileName(string name)
    {
        if (OperatingSystem.IsWindows())
        {
            return $"{name}-0.dll";
        }

        return OperatingSystem.IsMacOS() ? $"lib{name}.0.dylib" : $"lib{name}.so.0";
    }

    private static IEnumerable<string> FallbackDirectories()
    {
        var baseDirectory = AppContext.BaseDirectory;
        if (OperatingSystem.IsMacOS())
        {
            yield return Path.GetFullPath(Path.Combine(baseDirectory, "..", "Frameworks", "GStreamer.framework", "Versions", "1.0", "lib"));
            yield return "/opt/homebrew/lib";
            yield return "/usr/local/lib";
        }
        else if (OperatingSystem.IsWindows())
        {
            yield return Path.Combine(baseDirectory, "gstreamer", "win-x64", "bin");
            if (Environment.GetEnvironmentVariable("GSTREAMER_1_0_ROOT_MSVC_X86_64") is { Length: > 0 } root)
            {
                yield return Path.Combine(root, "bin");
            }
        }
    }
}
