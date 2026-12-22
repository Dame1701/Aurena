// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reactive.Disposables;
using System.Windows.Input;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.Icons;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;
using Serilog;

namespace Aurena;

// View-model for the floating mini player. It always carries the shared PlayerTransportViewModel (so the
// mini window reuses the real transport, in sync with the main window), and optionally an IAssistantAgent
// contributed by the Assistant plugin. When the agent is absent the AI lane hides and the mini player is
// just a compact transport — the reason the whole mini player lives in the host, not the plugin.
public sealed class MiniPlayerViewModel : ViewModelBase
{
    private readonly IAssistantAgent? _agent;
    private bool _isInsightOpen;
    private string _lastPrompt = "";

    public MiniPlayerViewModel(
        PlayerTransportViewModel transport,
        IDispatcher dispatcher,
        IMemoryMessageBus messageBus,
        IAssistantAgent? agent = null)
        : base(dispatcher, messageBus)
    {
        Transport = transport;
        _agent = agent;
        SendCommand = ReactiveCommand.CreateFromTask(SendAsync);
        ToggleInsightCommand = ReactiveCommand.Create(ToggleInsight);
        ClearConversationCommand = ReactiveCommand.Create(ClearConversation);

        // The master switch can be toggled live from the settings editor; when it flips, re-evaluate the AI
        // lane's visibility. The event arrives off the UI thread (bus lane), so marshal the notify through OnUi.
        if (_agent is not null)
        {
            _agent.EnabledChanged += OnAgentEnabledChanged;
            Disposables.Add(Disposable.Create(() => _agent.EnabledChanged -= OnAgentEnabledChanged));
        }
    }

    public PlayerTransportViewModel Transport { get; }

    // The "under the covers" panel: the tool calls the model issued for the last prompt, and the retained
    // conversation. Populated on demand (when the panel opens and after each prompt while it is open) so an
    // idle mini player does no bookkeeping.
    public ObservableCollection<AssistantCommand> LastCommands { get; } = [];

    public ObservableCollection<AssistantMessage> History { get; } = [];

    // Whether the insight panel below the prompt is expanded. The window grows to fit it while open.
    public bool IsInsightOpen
    {
        get => _isInsightOpen;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isInsightOpen, value);
            this.RaisePropertyChanged(nameof(InsightIcon));
        }
    }

    // Expand/contract glyph mirroring the editor panel's collapse toggle: arrows-out to expand when closed,
    // arrows-in to contract when open. Uses the vertical arrow variants directly (up/down, matching the
    // panel's downward expand) so no rotation is needed.
    public IconDescriptor InsightIcon => _isInsightOpen
        ? PackIconPhosphorIconsKind.ArrowsInLineVertical
        : PackIconPhosphorIconsKind.ArrowsOutLineVertical;

    public ICommand ToggleInsightCommand { get; }

    public ICommand ClearConversationCommand { get; }

    // Drives the visibility of the whole AI lane (prompt box, send button, feedback). No plugin → no agent
    // registered, or the agent's master switch (Settings → Assistant (MCP)) is off → this is false and the
    // mini player shows only the transport, with the window sized to the transport alone (no empty gap).
    public bool AssistantAvailable => _agent is { IsEnabled: true };

    public string Prompt
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = "";

    public string Feedback
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "";

    // The prompt just submitted, echoed inline before the status in subtle grey while a reply is being worked
    // on (only while IsBusy). Empty once the answer replaces "Thinking…", so just the answer shows. Quoted and
    // full-stopped so it reads as its own sentence ahead of the status, e.g. "play some muse". Thinking…
    public string PromptEcho => IsBusy && _lastPrompt.Length > 0 ? $"\"{_lastPrompt}\". " : "";

    public bool IsBusy
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(PromptEcho));
        }
    }

    public ICommand SendCommand { get; }

    private void OnAgentEnabledChanged(object? sender, EventArgs e) =>
        OnUi(() => this.RaisePropertyChanged(nameof(AssistantAvailable)));

    private async Task SendAsync()
    {
        var prompt = Prompt.Trim();
        if (_agent is null || prompt.Length == 0 || IsBusy)
        {
            return;
        }

        Prompt = "";
        _lastPrompt = prompt;
        IsBusy = true;
        Feedback = "Thinking…";

        // The agent loop runs off the UI thread and reports steps from there, so every write to a bound
        // property is marshalled through OnUi (ViewModelBase) — the mini window binds these live.
        var progress = new Progress<string>(step => OnUi(() => Feedback = step));
        try
        {
            var reply = await _agent.AskAsync(prompt, progress);
            OnUi(() => Feedback = reply);
        }
        catch (Exception ex)
        {
            OnUi(() => Feedback = $"Sorry — {FriendlyError.Describe(ex)}");
            Log.Logger.Error(ex, "The assistant failed to answer");
        }
        finally
        {
            OnUi(() =>
            {
                IsBusy = false;
                // Keep the panel live if the user has it open while prompting.
                if (IsInsightOpen)
                {
                    RefreshInsight();
                }
            });
        }
    }

    private void ToggleInsight()
    {
        IsInsightOpen = !IsInsightOpen;
        if (IsInsightOpen)
        {
            RefreshInsight();
        }
    }

    private void ClearConversation()
    {
        _agent?.ResetConversation();
        RefreshInsight();
    }

    // Snapshots the agent's current commands + history into the bound collections. Called on the UI thread
    // (from a command or inside OnUi), so the ObservableCollection writes are safe for the bindings.
    private void RefreshInsight()
    {
        if (_agent is null)
        {
            return;
        }

        LastCommands.Clear();
        foreach (var command in _agent.LastCommands)
        {
            LastCommands.Add(command);
        }

        History.Clear();
        foreach (var message in _agent.History)
        {
            History.Add(message);
        }
    }
}