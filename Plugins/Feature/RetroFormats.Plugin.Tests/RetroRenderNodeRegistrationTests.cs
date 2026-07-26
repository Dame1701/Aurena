// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using RetroFormats.Plugin.Engine;
using RetroFormats.Plugin.Registry;
using RetroFormats.Plugin.Settings;
using RetroFormats.Plugin.Workflow;

namespace RetroFormats.Plugin.Tests;

// The registry's node factory is LAZY — it runs when a workflow reaches the node, not at boot. So a plugin can
// start cleanly, log nothing amiss, and only fail when the user finally exports: exactly the kind of gap the
// app's startup log cannot close. These build the node the way the engine does, through a real container, so
// an unresolvable collaborator is a failing test rather than a faulted workflow months later.
public sealed class RetroRenderNodeRegistrationTests
{
    [Fact]
    public void TheRenderNode_IsRegisteredUnderItsLogicalName()
    {
        var registry = new FakeRegistry();

        new RetroRenderNodeRegistration().Register(registry);

        Assert.Equal(RetroRenderNode.LogicalName, registry.LogicalName);
    }

    [Fact]
    public void TheRegisteredFactory_BuildsTheNodeFromTheContainer()
    {
        var registry = new FakeRegistry();
        new RetroRenderNodeRegistration().Register(registry);

        var node = registry.Factory!(BuildProvider());

        Assert.IsType<RetroRenderNode>(node);
    }

    [Fact]
    public void ThePluginsOwnRegistrations_SatisfyTheNodesDependencies()
    {
        // AddWorkflowServices contributes the registration; AddEngineServices contributes the IRetroRenderer it
        // resolves. Pinning them together is what catches one being added without the other.
        var provider = BuildProvider();

        var registration = Assert.Single(provider.GetServices<IWorkflowNodeRegistration>());
        var registry = new FakeRegistry();
        registration.Register(registry);

        Assert.IsType<RetroRenderNode>(registry.Factory!(provider));
    }

    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<RetroAgentRegistry>();
        services.AddSingleton<RetroFormatsSettings>();
        services.AddEngineServices();
        services.AddWorkflowServices();
        return services.BuildServiceProvider();
    }

    // The real registry lives in Aurena.Workflow, which the plugin does not (and should not) reference — it
    // sees only the abstractions. Capturing the registration is all these tests need.
    private sealed class FakeRegistry : IWorkflowNodeRegistry
    {
        public string? LogicalName { get; private set; }
        public Func<IServiceProvider, IWorkflowNode>? Factory { get; private set; }

        public void Register(
            string logicalName, WorkflowNodeDisplay display, Func<IServiceProvider, IWorkflowNode> factory)
        {
            LogicalName = logicalName;
            Factory = factory;
        }

        public bool TryResolve(string logicalName, IServiceProvider services, out IWorkflowNode node) =>
            throw new NotSupportedException();

        public bool TryGetDisplay(string logicalName, out WorkflowNodeDisplay display) =>
            throw new NotSupportedException();
    }
}
