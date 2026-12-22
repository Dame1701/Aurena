// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Infrastructure.Data.Services;

namespace Aurena.Tests.Infrastructure;

// The macOS trash service's AppleScript building is the hardware-independent part (path escaping, the Finder
// delete command). These pin it; the actual osascript execution needs a real desktop session, exercised opt-in.
public sealed class MacTrashServiceTests
{
    [Fact]
    public void Osascript_InvokesFinderDeleteOnThePosixPath()
    {
        var (file, args) = MacTrashService.BuildOsascript("/Users/dg/Music/Album");

        Assert.Equal("/usr/bin/osascript", file);
        Assert.Equal("-e", args[0]);
        Assert.Equal("tell application \"Finder\" to delete POSIX file \"/Users/dg/Music/Album\"", args[1]);
    }

    [Fact]
    public void Escaping_QuotesAndBackslashes_CannotBreakOutOfTheAppleScriptString()
    {
        // A path containing a double-quote or backslash must be escaped so it stays inside the string literal.
        Assert.Equal("a\\\\b\\\"c", MacTrashService.EscapeForAppleScript("a\\b\"c"));
    }
}