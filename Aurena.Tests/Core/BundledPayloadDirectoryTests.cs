// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Aurena.Tests.Core;

// Where the shipped read-only payload (Plugins, Skins) lives relative to the running executable.
//
// Everywhere but a macOS .app it sits beside the executable. Inside a bundle it cannot: codesign
// treats every file under Contents/MacOS as nested code, so a payload directory there makes the
// whole-bundle seal fail and the app reaches users with a broken signature ("Aurena is damaged"
// rather than the ordinary unsigned-app prompt). The build script stages it in Contents/Resources
// instead, and this resolver is what finds it there.
public class BundledPayloadDirectoryTests
{
    private const string BundleExecutables = "/Applications/Aurena.app/Contents/MacOS/";
    private const string BundleResources = "/Applications/Aurena.app/Contents/Resources";

    [MacOnlyFact]
    public void Resolves_to_the_bundle_resources_directory_when_running_from_a_macos_app_bundle()
    {
        var resolved = AurenaPaths.ResolveBundledPayloadDirectory(
            BundleExecutables,
            directoryExists: path => path == BundleResources);

        Assert.Equal(BundleResources, resolved);
    }

    [Fact]
    public void Resolves_beside_the_executable_when_not_in_an_app_bundle()
    {
        const string plainDirectory = "/opt/aurena/";

        var resolved = AurenaPaths.ResolveBundledPayloadDirectory(
            plainDirectory,
            directoryExists: _ => true);

        Assert.Equal(plainDirectory, resolved);
    }

    // The layout is the build script's doing, so a bundle built before the move — or one a user has
    // rearranged — must still start rather than losing every plugin to a path that isn't there.
    [Fact]
    public void Falls_back_beside_the_executable_when_a_bundle_has_no_resources_directory()
    {
        var resolved = AurenaPaths.ResolveBundledPayloadDirectory(
            BundleExecutables,
            directoryExists: _ => false);

        Assert.Equal(BundleExecutables, resolved);
    }

    // A Windows path that happens to contain the segment names must not be mistaken for a bundle.
    [Fact]
    public void Ignores_a_windows_path_that_merely_contains_the_bundle_segment_names()
    {
        const string windowsDirectory = @"C:\Contents\MacOS\";

        var resolved = AurenaPaths.ResolveBundledPayloadDirectory(
            windowsDirectory,
            directoryExists: _ => true);

        Assert.Equal(windowsDirectory, resolved);
    }
}
