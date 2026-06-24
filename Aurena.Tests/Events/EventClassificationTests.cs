// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reflection;
using Aurena.Testing;

namespace Aurena.Tests.Events;

/// <summary>
///     Polices the Core + shell assemblies: every <c>AppEvent</c> must be classified as a domain or
///     integration event. Each plugin assembly is policed by its own test project (the plugin DLLs are
///     build-only references and never land in this project's output) — Playlists included, now that it
///     is a Core plugin (see Playlists.Plugin.Tests.EventClassificationTests).
/// </summary>
public class EventClassificationTests
{
    private static readonly string[] AssemblyNames =
    [
        "Aurena.Core", "Aurena.Audio", "Aurena.Infrastructure",
        "Aurena.UI", "Aurena"
    ];

    [Fact]
    public void Every_AppEvent_in_core_and_shell_is_classified()
    {
        var baseDir = AppContext.BaseDirectory;
        var assemblies = AssemblyNames
            .Select(name => Assembly.LoadFrom(Path.Combine(baseDir, name + ".dll")))
            .ToArray();

        EventClassificationAssert.AllClassified(assemblies);
    }
}
