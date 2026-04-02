// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Core.Extensions;

public static class TimeSpanExtensions
{
    public static string ToFormattedTime(this TimeSpan timeSpan)
    {
        if (timeSpan.Hours > 0)
        {
            return $"{timeSpan.Hours:D2}:{timeSpan.Minutes:D2}:{timeSpan.Seconds:D2}";
        }
        
        return $"{timeSpan.Minutes:D2}:{timeSpan.Seconds:D2}";
    }
}