// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reflection;
using Aurena.Testing;

namespace RetroFormats.Plugin.Tests;

public class EventClassificationTests
{
    [Fact]
    public void Every_AppEvent_is_classified()
        => EventClassificationAssert.AllClassified(Assembly.Load("RetroFormats.Plugin"));
}