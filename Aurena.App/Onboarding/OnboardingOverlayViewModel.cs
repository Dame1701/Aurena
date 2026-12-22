// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Windows.Input;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Extensibility;
using Aurena.UI;
using Avalonia.Threading;
using ReactiveUI;

namespace Aurena.Onboarding;

// The first-run tour, surfaced as a full-window shell overlay (IShellOverlay). It stays inert until
// OnboardingCoordinator publishes StartOnboardingRequestedEvent, then clicks the user through a short
// sequence: welcome → pick a music folder → watch it scan → where albums/retro appear (contributed by those
// plugins) → done. Core steps carry side effects (create the pool, switch to the Scan tab and start the
// scan); contributed steps only point at a tab. The overlay owns those side effects — a contributed step is
// behaviour-free — and marshals every UI write through ViewModelBase (the start event arrives off the UI
// thread).
internal sealed class OnboardingOverlayViewModel : ViewModelBase, IShellOverlay
{
    // The Scan tab the tour switches to; matches ScanHubViewModel.PluginName.
    private const string ScanPluginName = "Scan";

    // The Workflows tab; matches WorkflowsHubViewModel.PluginName.
    private const string WorkflowsPluginName = "Workflows";

    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly ImmutableArray<OnboardingStep> _steps;

    public OnboardingOverlayViewModel(
        IMemoryMessageBus messageBus,
        IMediaPoolService mediaPoolService,
        IEnumerable<IOnboardingStep> contributedSteps,
        IDispatcher? dispatcher = null)
        : base(dispatcher, messageBus)
    {
        _messageBus = messageBus;
        _mediaPoolService = mediaPoolService;
        _steps = BuildSteps(contributedSteps);

        var onStep = this.WhenAnyValue(x => x.IsActive);
        NextCommand = ReactiveCommand.Create(GoNext, this.WhenAnyValue(x => x.CanGoNext));
        BackCommand = ReactiveCommand.Create(GoBack, this.WhenAnyValue(x => x.CanGoBack));
        SkipCommand = ReactiveCommand.CreateFromTask(SkipAsync, onStep);
        FinishCommand = ReactiveCommand.Create(Complete, onStep);
        ChooseFolderCommand = ReactiveCommand.CreateFromTask(ChooseFolderAsync, this.WhenAnyValue(x => x.IsPickFolderStep));

        // Armed by the trigger once the launch state warrants a tour; delivery marshalled to the UI thread.
        SubscribeOnUi<StartOnboardingRequestedEvent>(_ => Activate());
    }

    /// <summary>
    ///     Supplied by the view: opens the OS folder picker and returns the chosen path, or null if the user
    ///     cancelled. Kept as a delegate (not a service) so the tour can reach the window's StorageProvider
    ///     the same way the Media Pools editor does, and so it is trivially stubbed in tests.
    /// </summary>
    public Func<Task<string?>>? ChooseFolderRequested { get; set; }

    /// <summary>
    ///     Supplied by the view: asks the user to confirm they meant to skip the tour, returning true to go
    ///     ahead and false to stay. Kept as a delegate (like <see cref="ChooseFolderRequested" />) so the tour
    ///     can raise the window's confirmation dialog, and so it is trivially stubbed in tests. When unset, Skip
    ///     completes without prompting.
    /// </summary>
    public Func<Task<bool>>? ConfirmSkipRequested { get; set; }

    // Whether the overlay is showing. False until the trigger fires and again once the tour ends, so the
    // view renders nothing (and swallows no input) the rest of the session.
    public bool IsActive
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // The current card's content (progress line, title, body). A fresh instance each step so the view's
    // TransitioningContentControl cross-fades between them.
    public OnboardingStepContent? CurrentStep
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // The anchor key of the control this step spotlights, or empty for a centred card with no spotlight.
    public string CurrentAnchorKey
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    // 1-based position; also the code-behind's cue to recompute the spotlight when the step changes.
    public int StepNumber
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int StepCount => _steps.Length;

    public bool CanGoBack
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Whether Next may advance from the current step. Every step but the pick-folder one allows it freely;
    // that one gates Next until a pool has actually been created.
    public bool CanGoNext
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // The last step shows Finish rather than Next.
    public bool IsLastStep
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // The pick-folder step shows the "Choose folder" action.
    public bool IsPickFolderStep
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Next is shown on every step except the pick-folder one (Choose folder acts there) and the last (Finish).
    public bool ShowNext
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Set once the user has picked a folder and the pool was created, which un-gates Next on the pick step.
    public bool HasCreatedPool
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ICommand NextCommand { get; }
    public ICommand BackCommand { get; }
    public ICommand SkipCommand { get; }
    public ICommand FinishCommand { get; }
    public ICommand ChooseFolderCommand { get; }

    // The current step index, private because navigation goes through GoNext/GoBack (which run each step's
    // enter side effect). Not a bound property — the derived readouts are.
    private int StepIndex { get; set; }

    // [welcome, pick-folder, scan] + whatever the plugins contribute (ordered) + [done]. Contributed steps
    // sit between "watch it scan" and the closing card; their absence just shortens the tour.
    private static ImmutableArray<OnboardingStep> BuildSteps(IEnumerable<IOnboardingStep> contributed)
    {
        var builder = ImmutableArray.CreateBuilder<OnboardingStep>();
        builder.Add(new OnboardingStep(
            "Welcome to Aurena",
            "Let's get your music in. This takes about a minute.",
            string.Empty,
            OnboardingStepKind.Info));
        builder.Add(new OnboardingStep(
            "Point Aurena at your music",
            "Choose the folder your music lives in. Aurena scans it in place — nothing is moved or copied.",
            string.Empty,
            OnboardingStepKind.PickFolder));
        builder.Add(new OnboardingStep(
            "Watch it come in",
            "Your music is scanning now. You can keep going while it works.",
            ScanPluginName, // anchors to the Scan tab, stamped with its PluginName
            OnboardingStepKind.Scan));
        builder.Add(new OnboardingStep(
            "Track the work here",
            "Scanning and importing run as workflows. Come to this tab any time to watch jobs progress or check what's happened.",
            WorkflowsPluginName, // anchors to (and switches to) the Workflows tab
            OnboardingStepKind.Info));

        foreach (var step in contributed.OrderBy(s => s.Order))
        {
            builder.Add(new OnboardingStep(step.Title, step.Body, step.AnchorKey, OnboardingStepKind.Info));
        }

        builder.Add(new OnboardingStep(
            "You're all set",
            "Your library is filling up. Enjoy your music.",
            string.Empty,
            OnboardingStepKind.Info,
            ScanPluginName)); // land back on Scan so the media is visible behind this farewell
        return builder.ToImmutable();
    }

    private void Activate()
    {
        if (IsActive)
        {
            return;
        }

        IsActive = true;
        StepIndex = 0;
        RefreshCurrent();
    }

    private void GoNext()
    {
        if (!CanGoNext || StepIndex >= _steps.Length - 1)
        {
            return;
        }

        StepIndex++;
        RefreshCurrent();
        ReflectTab(_steps[StepIndex]);

        // Only the forward entry into the scan step kicks the scan; going back to it must not restart one.
        if (_steps[StepIndex].Kind == OnboardingStepKind.Scan)
        {
            _messageBus.Publish(new StartMediaScanRequestedEvent());
        }
    }

    private void GoBack()
    {
        if (StepIndex == 0)
        {
            return;
        }

        StepIndex--;
        RefreshCurrent();
        ReflectTab(_steps[StepIndex]);
    }

    private async Task ChooseFolderAsync()
    {
        if (ChooseFolderRequested is null)
        {
            return;
        }

        var path = await ChooseFolderRequested();
        if (string.IsNullOrWhiteSpace(path))
        {
            // Cancelled — stay on the pick step so the user can try again.
            return;
        }

        // First pool, so it is the default. Auto-name from the folder (e.g. …/Music → "Music"); the pool's
        // creation is what OnboardingCompletionCoordinator watches to mark onboarding complete.
        await _mediaPoolService.AddAsync(DeriveName(path), path.Trim(), true);
        HasCreatedPool = true;
        RefreshCurrent();

        // Straight on to the scan step now there's something to scan.
        GoNext();
    }

    // Skip asks for confirmation first (a mis-click on Skip would otherwise dismiss the tour for good). The view
    // supplies the prompt; with no prompt wired, Skip completes directly.
    private async Task SkipAsync()
    {
        if (ConfirmSkipRequested is { } confirm && !await confirm())
        {
            return;
        }

        Complete();
    }

    // Ends the tour (Finish or Skip): records completion so it never shows again — even if the user skipped
    // without adding a pool — and hides the overlay.
    private void Complete()
    {
        _messageBus.Publish(new OnboardingSettingsChangedEvent(true));
        IsActive = false;
    }

    // Bring the tab a step points at to the front, so the user sees the real content (the filling Scan hub,
    // then the Albums and Retro libraries) behind the card. Defaults to the step's anchor (tab = PluginName);
    // ShowTab overrides it for a step that switches tab without a spotlight. A step with neither leaves the
    // current tab alone.
    private void ReflectTab(OnboardingStep step)
    {
        var tab = step.ShowTab ?? step.AnchorKey;
        if (!string.IsNullOrEmpty(tab))
        {
            _messageBus.Publish(new RequestPluginTabChangeEvent(tab));
        }
    }

    private void RefreshCurrent()
    {
        var step = _steps[StepIndex];
        StepNumber = StepIndex + 1;
        CurrentStep = new OnboardingStepContent($"Step {StepNumber} of {StepCount}", step.Title, step.Body);
        CurrentAnchorKey = step.AnchorKey;
        IsLastStep = StepIndex == _steps.Length - 1;
        IsPickFolderStep = step.Kind == OnboardingStepKind.PickFolder;
        ShowNext = !IsLastStep && step.Kind != OnboardingStepKind.PickFolder;
        CanGoBack = StepIndex > 0;
        // The pick step blocks Next until a pool exists; every other step (except the last, which shows
        // Finish) advances freely.
        CanGoNext = !IsLastStep && (step.Kind != OnboardingStepKind.PickFolder || HasCreatedPool);
    }

    // Last path segment, tolerant of a trailing separator (Path.GetFileName returns "" for a trailing slash).
    private static string DeriveName(string path)
    {
        var name = Path.GetFileName(path.Trim().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return string.IsNullOrWhiteSpace(name) ? "Music" : name;
    }

    private enum OnboardingStepKind
    {
        Info,
        PickFolder,
        Scan
    }

    // AnchorKey drives the spotlight (and, by default, the tab to bring forward). ShowTab lets a step bring a
    // tab forward *without* spotlighting it — the closing step switches to Scan so the user sees media arriving
    // behind a centred farewell card. When null, the tab shown follows AnchorKey.
    private sealed record OnboardingStep(
        string Title,
        string Body,
        string AnchorKey,
        OnboardingStepKind Kind,
        string? ShowTab = null);
}

// The card's bound content — a new instance each step so the view's TransitioningContentControl cross-fades.
internal sealed record OnboardingStepContent(string Progress, string Title, string Body);