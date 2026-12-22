// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.Tests.UI;

// MediaPluginViewModel drives initialisation off ReactiveUI's WhenActivated, which re-fires every time the
// tab's view re-attaches — i.e. on every tab switch, not just the first. The base splits that into two
// hooks: InitialiseAsync (each activation) and InitialiseOnceAsync (first activation only, gated centrally
// so no tab hand-rolls its own guard). These tests pin that contract: the once-hook re-running on every
// switch is exactly the bug (a re-streamed library, a rebuilt badge strip flickering) the split removes.
public sealed class MediaPluginInitialisationTests
{
    [Fact]
    public void InitialiseOnceAsync_RunsOnceAcrossRepeatedActivations()
    {
        var vm = new InitCountingPlugin();

        vm.Activator.Activate();
        vm.Activator.Deactivate();
        vm.Activator.Activate();
        vm.Activator.Deactivate();
        vm.Activator.Activate();

        Assert.Equal(1, vm.OnceCount);
    }

    [Fact]
    public void InitialiseAsync_RunsOnEveryActivation()
    {
        var vm = new InitCountingPlugin();

        vm.Activator.Activate();
        vm.Activator.Deactivate();
        vm.Activator.Activate();
        vm.Activator.Deactivate();
        vm.Activator.Activate();

        Assert.Equal(3, vm.EveryCount);
    }

    // Counts how many times each hook fires. The plugin base runs both synchronously off activation when the
    // hook bodies complete synchronously, so the counts are readable immediately after Activate().
    private sealed class InitCountingPlugin : MediaPluginViewModel
    {
        public int EveryCount { get; private set; }
        public int OnceCount { get; private set; }

        public override IconDescriptor Icon => PackIconPhosphorIconsKind.File;
        public override string FriendlyName => "Init probe";
        public override string PluginName => "InitProbe";

        protected override Task InitialiseAsync()
        {
            EveryCount++;
            return Task.CompletedTask;
        }

        protected override Task InitialiseOnceAsync()
        {
            OnceCount++;
            return Task.CompletedTask;
        }

        protected override void ScanForMedia()
        {
        }
    }
}