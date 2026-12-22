// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reflection;
using Aurena.Testing;

namespace Aurena.Windows.Tests;

public class EventClassificationTests
{
    [Fact]
    public void Every_AppEvent_in_the_head_is_classified()
    {
        var head = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "Aurena.dll"));

        EventClassificationAssert.AllClassified([head]);
    }
}
