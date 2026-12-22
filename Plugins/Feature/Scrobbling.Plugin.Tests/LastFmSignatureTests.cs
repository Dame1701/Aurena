// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Scrobbling.Plugin.Scrobbling.LastFm;

namespace Scrobbling.Plugin.Tests;

public sealed class LastFmSignatureTests
{
    [Fact]
    public void Compute_is_a_32_char_lowercase_hex_hash()
    {
        var sig = LastFmSignature.Compute(new Dictionary<string, string>
        {
            ["a"] = "1"
        }, "secret");

        Assert.Equal(32, sig.Length);
        Assert.Matches("^[0-9a-f]{32}$", sig);
    }

    [Fact]
    public void Compute_is_independent_of_parameter_insertion_order()
    {
        var a = LastFmSignature.Compute(
            new Dictionary<string, string>
            {
                ["method"] = "track.scrobble",
                ["artist"] = "Blur"
            }, "s");
        var b = LastFmSignature.Compute(
            new Dictionary<string, string>
            {
                ["artist"] = "Blur",
                ["method"] = "track.scrobble"
            }, "s");

        Assert.Equal(a, b);
    }

    [Fact]
    public void Compute_excludes_format_and_api_sig_from_the_signature()
    {
        var signed = LastFmSignature.Compute(
            new Dictionary<string, string>
            {
                ["method"] = "auth.getSession"
            }, "s");
        var withNoise = LastFmSignature.Compute(
            new Dictionary<string, string>
            {
                ["method"] = "auth.getSession",
                ["format"] = "json",
                ["api_sig"] = "whatever"
            }, "s");

        Assert.Equal(signed, withNoise);
    }

    [Fact]
    public void Compute_changes_when_a_signed_value_changes()
    {
        var a = LastFmSignature.Compute(new Dictionary<string, string>
        {
            ["track"] = "Song 1"
        }, "s");
        var b = LastFmSignature.Compute(new Dictionary<string, string>
        {
            ["track"] = "Song 2"
        }, "s");

        Assert.NotEqual(a, b);
    }

    [Fact]
    public void Signed_adds_the_api_sig_parameter()
    {
        var signed = LastFmSignature.Signed(
            new Dictionary<string, string>
            {
                ["method"] = "track.scrobble"
            }, "s");

        Assert.True(signed.ContainsKey("api_sig"));
        Assert.Equal(32, signed["api_sig"].Length);
    }
}