// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using System.Reactive.Linq;
using System.Windows.Input;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Extensibility;
using Aurena.Onboarding;
using NSubstitute;
using ReactiveUI;

namespace Aurena.Tests.UI;

// The onboarding overlay's behaviour: inert until the trigger fires, then it clicks the user through
// welcome → pick folder → scan → contributed steps → done, creating the pool and kicking the scan along the
// way, and records completion when the tour ends. Driven with a SyncBus + ImmediateDispatcher so the whole
// flow is synchronous and observable.
public sealed class OnboardingOverlayViewModelTests
{
    private readonly SyncBus _bus = new();
    private readonly IMediaPoolService _mediaPoolService = Substitute.For<IMediaPoolService>();

    private OnboardingOverlayViewModel Create(params IOnboardingStep[] contributed)
        => new(_bus, _mediaPoolService, contributed, new ImmediateDispatcher());

    private static async Task Invoke(ICommand command)
        => await ((ReactiveCommand<Unit, Unit>)command).Execute();

    private static IOnboardingStep Step(int order, string title, string anchor)
    {
        var step = Substitute.For<IOnboardingStep>();
        step.Order.Returns(order);
        step.Title.Returns(title);
        step.Body.Returns($"{title} body");
        step.AnchorKey.Returns(anchor);
        return step;
    }

    private void Start() => _bus.Publish(new StartOnboardingRequestedEvent());

    [Fact]
    public void StartsInert_UntilTriggerFires()
    {
        var vm = Create();

        Assert.False(vm.IsActive);
    }

    [Fact]
    public void TriggerFires_ActivatesOnWelcomeStep()
    {
        var vm = Create();

        Start();

        Assert.True(vm.IsActive);
        Assert.Equal(1, vm.StepNumber);
        Assert.False(vm.CanGoBack);
        Assert.Equal("Welcome to Aurena", vm.CurrentStep!.Title);
    }

    [Fact]
    public async Task PickFolderStep_GatesNext_UntilAPoolIsCreated()
    {
        var vm = Create();
        Start();
        await Invoke(vm.NextCommand); // → pick-folder step

        Assert.True(vm.IsPickFolderStep);
        Assert.False(vm.CanGoNext);
    }

    [Fact]
    public async Task ChoosingAFolder_CreatesDefaultPool_AndAdvancesToScan()
    {
        var vm = Create();
        vm.ChooseFolderRequested = () => Task.FromResult<string?>("/Users/me/Music");
        Start();
        await Invoke(vm.NextCommand); // → pick-folder

        await Invoke(vm.ChooseFolderCommand);

        await _mediaPoolService.Received(1).AddAsync("Music", "/Users/me/Music", true);
        Assert.True(vm.HasCreatedPool);
        // Auto-advanced onto the scan step, which brings the Scan tab forward and starts the scan.
        Assert.Contains(_bus.Published, e => e is RequestPluginTabChangeEvent { PluginName: "Scan" });
        Assert.Contains(_bus.Published, e => e is StartMediaScanRequestedEvent);
    }

    [Fact]
    public async Task CancellingTheFolderPicker_CreatesNoPool_AndStaysOnPickStep()
    {
        var vm = Create();
        vm.ChooseFolderRequested = () => Task.FromResult<string?>(null);
        Start();
        await Invoke(vm.NextCommand); // → pick-folder

        await Invoke(vm.ChooseFolderCommand);

        await _mediaPoolService.DidNotReceiveWithAnyArgs().AddAsync(default!, default!, default);
        Assert.False(vm.HasCreatedPool);
        Assert.True(vm.IsPickFolderStep);
    }

    [Fact]
    public async Task ContributedSteps_AppearOrderedBetweenScanAndDone()
    {
        var vm = Create(Step(20, "Retro lives here", "retro"), Step(10, "Albums live here", "albums"));
        vm.ChooseFolderRequested = () => Task.FromResult<string?>("/music");
        Start();

        Assert.Equal(7, vm.StepCount); // welcome, pick, scan, workflows, albums(10), retro(20), done

        var titles = new List<string>
        {
            vm.CurrentStep!.Title
        }; // welcome
        await Invoke(vm.NextCommand); // → pick
        titles.Add(vm.CurrentStep!.Title);
        await Invoke(vm.ChooseFolderCommand); // creates pool → auto-advance to scan
        titles.Add(vm.CurrentStep!.Title);
        while (!vm.IsLastStep)
        {
            await Invoke(vm.NextCommand);
            titles.Add(vm.CurrentStep!.Title);
        }

        Assert.Equal(
            new[]
            {
                "Welcome to Aurena",
                "Point Aurena at your music",
                "Watch it come in",
                "Track the work here",
                "Albums live here",
                "Retro lives here",
                "You're all set"
            },
            titles);
    }

    [Fact]
    public async Task EnteringAContributedStep_SwitchesToThatTab_SoItsContentShows()
    {
        var vm = Create(Step(10, "Albums live here", "Albums"), Step(20, "Retro lives here", "Retro"));
        vm.ChooseFolderRequested = () => Task.FromResult<string?>("/music");
        Start();
        await Invoke(vm.NextCommand); // → pick
        await Invoke(vm.ChooseFolderCommand); // pool + auto-advance to scan
        await Invoke(vm.NextCommand); // → Workflows (core step between scan and the contributed ones)
        _bus.Published.Clear();

        await Invoke(vm.NextCommand); // → Albums
        Assert.Contains(_bus.Published, e => e is RequestPluginTabChangeEvent { PluginName: "Albums" });

        await Invoke(vm.NextCommand); // → Retro
        Assert.Contains(_bus.Published, e => e is RequestPluginTabChangeEvent { PluginName: "Retro" });
    }

    [Fact]
    public async Task Skipping_RecordsCompletion_AndHidesOverlay()
    {
        var vm = Create();
        Start();

        await Invoke(vm.SkipCommand);

        Assert.False(vm.IsActive);
        Assert.Contains(_bus.Published, e => e is OnboardingSettingsChangedEvent { Completed: true });
    }

    [Fact]
    public async Task Skipping_WhenConfirmationDeclined_KeepsTheTourRunning()
    {
        var vm = Create();
        vm.ConfirmSkipRequested = () => Task.FromResult(false);
        Start();

        await Invoke(vm.SkipCommand);

        // The user thought better of it — the tour stays on its current step and completion is not recorded.
        Assert.True(vm.IsActive);
        Assert.DoesNotContain(_bus.Published, e => e is OnboardingSettingsChangedEvent);
    }

    [Fact]
    public async Task Skipping_WhenConfirmationAccepted_RecordsCompletion_AndHidesOverlay()
    {
        var vm = Create();
        vm.ConfirmSkipRequested = () => Task.FromResult(true);
        Start();

        await Invoke(vm.SkipCommand);

        Assert.False(vm.IsActive);
        Assert.Contains(_bus.Published, e => e is OnboardingSettingsChangedEvent { Completed: true });
    }

    [Fact]
    public async Task LastStep_ShowsFinish_WhichCompletes()
    {
        var vm = Create();
        vm.ChooseFolderRequested = () => Task.FromResult<string?>("/music");
        Start();

        await Invoke(vm.NextCommand); // → pick
        await Invoke(vm.ChooseFolderCommand); // creates pool → auto-advance to scan
        RequestPluginTabChangeEvent? lastTabChange = null;
        while (!vm.IsLastStep)
        {
            await Invoke(vm.NextCommand);
            lastTabChange = _bus.Published.OfType<RequestPluginTabChangeEvent>().LastOrDefault() ?? lastTabChange;
        }

        Assert.True(vm.IsLastStep);
        // Arriving on the closing step switches back to the Scan tab (behind the farewell card) so the user sees
        // their media coming in — even though that last step shows no spotlight.
        Assert.Equal("Scan", lastTabChange?.PluginName);

        await Invoke(vm.FinishCommand);
        Assert.False(vm.IsActive);
        Assert.Contains(_bus.Published, e => e is OnboardingSettingsChangedEvent { Completed: true });
    }
}