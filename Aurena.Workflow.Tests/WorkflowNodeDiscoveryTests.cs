// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Workflow.Execution;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Workflow.Tests;

// The engine discovers nodes by reflection at boot — the single, unified way a node reaches the registry.
// FakeNode is internal to this test assembly, so this also proves the discoverer (which lives in the engine
// assembly) can read a node's identity off a freshly-built NodeIdentity and construct the internal node across
// the assembly boundary via ActivatorUtilities — the exact real-world shape.
public sealed class WorkflowNodeDiscoveryTests
{
    [Fact]
    public void PopulateInto_DiscoversNodesByReflection_AndResolvesAndDisplaysThem()
    {
        // Arrange — a provider carrying the node's DI dependency, and a discovery over just this assembly.
        var provider = new ServiceCollection()
            .AddSingleton<FakeNodeMonitor>()
            .BuildServiceProvider();
        var registry = new WorkflowNodeRegistry();
        var discovery = new WorkflowNodeDiscovery(
            () => new[]
            {
                typeof(FakeNode).Assembly
            }, NullLogger<WorkflowNodeDiscovery>.Instance);

        // Act
        discovery.PopulateInto(registry);

        // Assert — the identity's name resolves to a real, constructed node (built from the scope, across the
        // assembly boundary, into an internal type)…
        Assert.True(registry.TryResolve(FakeNode.LogicalName, provider, out var node));
        Assert.IsType<FakeNode>(node);

        // …and its display comes from the identity, not a hand-written registration.
        Assert.True(registry.TryGetDisplay(FakeNode.LogicalName, out var display));
        Assert.Equal("Fake", display.Label);
    }

    [Fact]
    public void PopulateInto_ReadsTheCrashResumePolicyOffTheNodeType()
    {
        // §19.3: the marker is discovered from the type, so recovery can ask whether a node may resume without
        // constructing it — a node that must not resume must not be built, let alone started.
        var registry = new WorkflowNodeRegistry();
        var discovery = new WorkflowNodeDiscovery(
            () => new[]
            {
                typeof(FakeNode).Assembly
            }, NullLogger<WorkflowNodeDiscovery>.Instance);

        discovery.PopulateInto(registry);

        Assert.True(registry.ResumesAfterRestart(FakeNode.LogicalName));
        Assert.False(registry.ResumesAfterRestart(VolatileFakeNode.LogicalName));
    }

    [Fact]
    public void PopulateInto_IgnoresAssembliesThatCannotDefineNodes()
    {
        // An assembly that does not reference the abstractions cannot contain a node, and must be skipped
        // rather than scanned — the guard that keeps discovery off framework/vendored assemblies.
        var registry = new WorkflowNodeRegistry();
        var discovery = new WorkflowNodeDiscovery(
            () => new[]
            {
                typeof(string).Assembly
            }, NullLogger<WorkflowNodeDiscovery>.Instance);

        discovery.PopulateInto(registry);

        Assert.False(registry.TryResolve(FakeNode.LogicalName, null!, out _));
    }
}