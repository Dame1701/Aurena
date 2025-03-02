// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.RegularExpressions;

namespace MusicPlayer.Core;

public static partial class StringExtensions
{
    public static string SanatiseName(this string str)
    {
        return str.FilterOutTextInParenthesis().FilterOutTextInSquareParenthesis().Trim();
    }
    
    public static string FilterOutTextInSquareParenthesis(this string str)
    {
        return FilterSquareParenthesis().Replace(str, string.Empty);
    }
    public static string FilterOutTextInParenthesis(this string str)
    {
        return FilterParenthesis().Replace(str, string.Empty);
    }

    [GeneratedRegex(@"\s*\(.*?\)")]
    private static partial Regex FilterParenthesis();
    
    [GeneratedRegex(@"\s*\[.*?\]")]
    private static partial Regex FilterSquareParenthesis();
}