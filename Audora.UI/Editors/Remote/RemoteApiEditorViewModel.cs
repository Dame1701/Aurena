// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using System.Reactive.Disposables;
using Audora.Core.Configuration;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Material.Icons;
using ReactiveUI;

namespace Audora.UI.Editors.Remote;

public class RemoteApiEditorViewModel : EditorViewModel
{
    private readonly IMemoryMessageBus _messageBus;
    private bool _enabled;
    private int _port;
    private string _status = string.Empty;

    // Designer constructor
    public RemoteApiEditorViewModel() : this(new NullMessageBus(), new RemoteApiSettings())
    {
    }

    public RemoteApiEditorViewModel(IMemoryMessageBus messageBus, RemoteApiSettings settings)
    {
        _messageBus = messageBus;
        _enabled = settings.Enabled;
        _port = settings.Port;

        ApplyCommand = ReactiveCommand.Create(Apply);

        _ = messageBus.Subscribe<RemoteApiStateChangedEvent>(OnStateChanged);
    }

    public override MaterialIconKind Icon => MaterialIconKind.Remote;
    public override string FriendlyName => "Remote";
    public override string EditorName => "Remote";
    public override double MinWidth => 500;

    public bool Enabled
    {
        get => _enabled;
        set => this.RaiseAndSetIfChanged(ref _enabled, value);
    }

    public int Port
    {
        get => _port;
        set => this.RaiseAndSetIfChanged(ref _port, value);
    }

    public string Status
    {
        get => _status;
        set => this.RaiseAndSetIfChanged(ref _status, value);
    }

    public ReactiveCommand<Unit, Unit> ApplyCommand { get; }

    private void Apply()
    {
        _messageBus.Publish(new RemoteApiSettingsChangedEvent(_enabled, _port));
        Status = _enabled ? $"Applying on port {_port}…" : "Stopping…";
    }

    private void OnStateChanged(RemoteApiStateChangedEvent e)
    {
        Status = e.Running ? $"Running on port {e.Port}" : "Stopped";
    }

    private sealed class NullMessageBus : IMemoryMessageBus
    {
        public IDisposable Subscribe<T>(Action<T> handler) => Disposable.Empty;
        public IDisposable SubscribeAsync<T>(Func<T, Task> handler) => Disposable.Empty;
        public void Publish<T>(T domainEvent) where T : class { }
    }
}
