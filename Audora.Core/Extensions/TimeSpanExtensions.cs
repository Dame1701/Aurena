// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Core.Extensions;

public static class TimeSpanExtensions
{
    public static string ToMinutesSeconds(this TimeSpan timeSpan)
    {
        return $"{timeSpan.Minutes}:{timeSpan.Seconds:D2}";
    }
}