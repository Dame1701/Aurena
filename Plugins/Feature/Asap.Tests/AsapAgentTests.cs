// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Agent.Player.Asap;
using Polycode.NostalgicPlayer.Kit.Containers;
using Polycode.NostalgicPlayer.Kit.Streams;
using RetroFormats.Plugin.Engine;
using Xunit;
// The agent type and this test's namespace both end in "Asap", so the bare name binds to the namespace;
// alias the agent so `new AsapAgent(...)` is unambiguous.
using AsapAgent = Polycode.NostalgicPlayer.Agent.Player.Asap.Asap;

namespace Asap.Tests;

// Covers the agent's declared surface and its wiring to the worker — no tune required, so this runs
// everywhere. The playback path itself is exercised by AsapWorkerTests / AsapWavDumpTests (fixture-gated).
//   dotnet test --filter AsapAgentTests -l "console;verbosity=detailed"
public sealed class AsapAgentTests
{
    // The format id the agent advertises. Must equal the worker's settings-owner id (below): the host keys the
    // per-agent settings section off it, so a mismatch would silently orphan the "DefaultLengthSeconds" setting.
    private static readonly Guid AsapFormatId = Guid.Parse("3182DF70-44B4-4F26-9420-813A1233196E");

    [Fact]
    public void Agent_advertises_the_single_ASAP_format()
    {
        var agent = new AsapAgent(new StubAgentWorkerFactory());

        Assert.Equal("ASAP", agent.Name);
        var info = Assert.Single(agent.AgentInformation);
        Assert.Equal("ASAP", info.Name);
        Assert.Equal(AsapFormatId, info.TypeId);
    }

    [Fact]
    public void CreateInstance_returns_an_ASAP_worker()
    {
        var agent = new AsapAgent(new StubAgentWorkerFactory());

        var worker = agent.CreateInstance(AsapFormatId);

        Assert.IsType<AsapWorker>(worker);
    }

    // The agent's format id and the worker's settings-owner id are declared in two separate files; this pins
    // them together so a future edit to one can't drift from the other unnoticed.
    [Fact]
    public void Worker_settings_id_matches_the_advertised_format_id()
    {
        var worker = new AsapWorker(new TestSettingsFactory());

        Assert.Equal(AsapFormatId, worker.GetSettingsAgentId());
    }

    [Fact]
    public void Worker_claims_the_expected_POKEY_extensions()
    {
        var worker = new AsapWorker(new TestSettingsFactory());

        // The canonical SAP plus the native composer formats. Kept in sync with the registry's routing list.
        string[] expected = ["sap", "cmc", "cm3", "cmr", "cms", "dmc", "dlt", "mpt", "mpd", "rmt", "tmc", "tm8", "tm2", "fc"];
        Assert.Equal(expected, worker.FileExtensions);
    }

    // Identify must fail *gracefully* on files it doesn't own: an extension it doesn't claim is rejected up
    // front, and a claimed extension carrying non-ASAP bytes is rejected by the parse (ASAPFormatException,
    // swallowed) — never thrown out of Identify.
    [Theory]
    [InlineData("not-a-tune.txt")]
    [InlineData("garbage.sap")]
    public void Identify_rejects_non_ASAP_content_without_throwing(string fileName)
    {
        var worker = new AsapWorker(new TestSettingsFactory());
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}-{fileName}");
        File.WriteAllBytes(path, "this is plainly not a POKEY tune"u8.ToArray());

        try
        {
            using var loader = new SimpleLoader(path);
            using var stream = loader.OpenFile();
            var fileInfo = new PlayerFileInfo(path, new ModuleStream(stream, false), loader);

            Assert.Equal(AgentResult.Unknown, worker.Identify(fileInfo));
        }
        finally
        {
            File.Delete(path);
        }
    }
}