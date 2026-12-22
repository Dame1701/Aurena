// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Security.Cryptography;
using System.Text;

namespace Scrobbling.Plugin.Scrobbling.LastFm;

/// <summary>
///     Computes the <c>api_sig</c> every signed Last.fm call needs: sort the request parameters by name,
///     concatenate them as <c>name+value</c> with no separators, append the shared secret, and md5-hash the
///     result to lowercase hex. <c>format</c> and <c>api_sig</c> itself are excluded from the signature.
/// </summary>
internal static class LastFmSignature
{
    public static string Compute(IReadOnlyDictionary<string, string> parameters, string secret)
    {
        var sb = new StringBuilder();
        foreach (var key in parameters.Keys
                     .Where(k => k is not ("format" or "api_sig" or "callback"))
                     .OrderBy(k => k, StringComparer.Ordinal))
        {
            sb.Append(key).Append(parameters[key]);
        }

        sb.Append(secret);
        return Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    /// <summary>
    ///     Returns <paramref name="parameters" /> with the computed <c>api_sig</c> added — the ready-to-send
    ///     parameter set for a signed call (the caller adds <c>format=json</c> after, which is unsigned).
    /// </summary>
    public static Dictionary<string, string> Signed(Dictionary<string, string> parameters, string secret)
    {
        parameters["api_sig"] = Compute(parameters, secret);
        return parameters;
    }
}