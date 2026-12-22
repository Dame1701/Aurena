// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Avalonia.Controls.Templates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;

namespace Aurena.Tests.Startup;

// Pins the order-dependent startup sequence without Avalonia or a live container: a recording
// IStartupView stands in for the splash/main-window reveal (the host's IStartupView is internal, so
// NSubstitute can't proxy it — it is the one hand-written double here), and a non-existent plugins
// directory makes the plugin scan a no-op so the test exercises only the orchestration.
public class StartupOrchestratorTests
{
    private static readonly string NoPluginsPath =
        Path.Combine(Path.GetTempPath(), "aurena-tests-no-plugins-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task RunAsync_starts_hosted_services_builds_engine_then_reveals_window()
    {
        var first = Substitute.For<IHostedService>();
        var second = Substitute.For<IHostedService>();
        var engineConstructed = false;

        var collection = new ServiceCollection();
        collection.AddSubstitute<IMemoryMessageBus>();
        collection.AddSingleton(first);
        collection.AddSingleton(second);
        collection.AddSingleton(_ =>
        {
            engineConstructed = true;
            return Substitute.For<IMediaPlayerEngine>();
        });

        var view = new FakeStartupView();
        var orchestrator = new StartupOrchestrator(
            collection, new DataTemplates(), NoPluginsPath, view);

        var provider = await orchestrator.RunAsync();

        await first.Received(1).StartAsync(Arg.Any<CancellationToken>());
        await second.Received(1).StartAsync(Arg.Any<CancellationToken>());
        Assert.True(engineConstructed);
        Assert.Equal(1, view.ShowCount);
        Assert.Same(provider, view.RevealedWith);

        // Status order: services build → each hosted service → media engine.
        Assert.Contains("Initialising services...", view.Statuses);
        Assert.Contains("Starting media engine...", view.Statuses);
        Assert.True(
            view.Statuses.IndexOf("Initialising services...")
            < view.Statuses.IndexOf("Starting media engine..."));
    }

    // The host's IStartupView is internal, so NSubstitute cannot proxy it; this records the reveal.
    private sealed class FakeStartupView : IStartupView
    {
        public List<string> Statuses { get; } = [];
        public int ShowCount { get; private set; }
        public IServiceProvider? RevealedWith { get; private set; }

        public void ReportStatus(string status) => Statuses.Add(status);

        public Task ShowMainWindowAsync(IServiceProvider services)
        {
            ShowCount++;
            RevealedWith = services;
            return Task.CompletedTask;
        }
    }
}