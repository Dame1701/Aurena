// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;

namespace Audora.Extensions;

public static class TimeSpanExtensions
{
    public static string ToMinutesSeconds(this TimeSpan timeSpan)
    {
        return $"{timeSpan.Minutes}:{timeSpan.Seconds:D2}";
    }
}