// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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
