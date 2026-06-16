// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reflection;
using Aurena.Testing;

namespace AudioTransformation.Plugin.Tests;

public class EventClassificationTests
{
    [Fact]
    public void Every_AppEvent_is_classified()
        => EventClassificationAssert.AllClassified(Assembly.Load("AudioTransformation.Plugin"));
}
