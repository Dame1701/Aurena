// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Aurena.UI.Common;
using Avalonia.Threading;
using ReactiveUI;

namespace Aurena;

// View-model for the floating mini player. It always carries the shared PlayerTransportViewModel (so the
// mini window reuses the real transport, in sync with the main window), and optionally an IAssistantAgent
// contributed by the Assistant plugin. When the agent is absent the AI lane hides and the mini player is
// just a compact transport — the reason the whole mini player lives in the host, not the plugin.
public sealed class MiniPlayerViewModel : ViewModelBase
{
    private readonly IAssistantAgent? _agent;
    private string _prompt = "";
    private string _feedback = "";
    private bool _isBusy;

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
    }

    public PlayerTransportViewModel Transport { get; }

    // Drives the visibility of the whole AI lane (prompt box, send button, feedback). No plugin → no
    // agent registered → this is false and the mini player shows only the transport.
    public bool AssistantAvailable => _agent is not null;

    public string Prompt
    {
        get => _prompt;
        set => this.RaiseAndSetIfChanged(ref _prompt, value);
    }

    public string Feedback
    {
        get => _feedback;
        private set => this.RaiseAndSetIfChanged(ref _feedback, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => this.RaiseAndSetIfChanged(ref _isBusy, value);
    }

    public ICommand SendCommand { get; }

    private async Task SendAsync()
    {
        var prompt = Prompt.Trim();
        if (_agent is null || prompt.Length == 0 || IsBusy)
        {
            return;
        }

        Prompt = "";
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
            OnUi(() => Feedback = $"Sorry — {ex.Message}");
        }
        finally
        {
            OnUi(() => IsBusy = false);
        }
    }
}
