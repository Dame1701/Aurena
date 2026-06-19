// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Extensions;

public static class TimeSpanExtensions
{
    public static string ToFormattedTime(this TimeSpan timeSpan, bool alwaysShowHours = false)
    {
        return alwaysShowHours || timeSpan.Hours > 0
            ? $"{timeSpan.Hours:D2}:{timeSpan.Minutes:D2}:{timeSpan.Seconds:D2}"
            : $"{timeSpan.Minutes:D2}:{timeSpan.Seconds:D2}";
    }
}