// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Reactive;
using Audora.Core.Configuration;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using ReactiveUI;

namespace Audora.UI.Editors;

public class SubsonicSettingsViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;
    private string _subsonicApiKey;
    private bool _subsonicEnabled;
    private string _subsonicPassword;
    private int _subsonicPort;
    private string _subsonicStatus = string.Empty;
    private string _subsonicUsername;

    public SubsonicSettingsViewModel() : this(DesignStubs.MessageBus, new SubsonicSettings())
    {
    }

    public SubsonicSettingsViewModel(IMemoryMessageBus messageBus, SubsonicSettings settings)
    {
        _messageBus = messageBus;
        _subsonicEnabled = settings.Enabled;
        _subsonicPort = settings.Port;
        _subsonicUsername = settings.Username;
        _subsonicPassword = settings.Password;
        _subsonicApiKey = settings.ApiKey;

        ApplySubsonicCommand = ReactiveCommand.Create(ApplySubsonic);
        GenerateApiKeyCommand = ReactiveCommand.Create(GenerateApiKey);

        messageBus.Subscribe<SubsonicServerStateChangedEvent>(OnServerStateChanged).BindToApplicationLifetime();
    }

    public bool SubsonicEnabled
    {
        get => _subsonicEnabled;
        set => this.RaiseAndSetIfChanged(ref _subsonicEnabled, value);
    }

    public int SubsonicPort
    {
        get => _subsonicPort;
        set => this.RaiseAndSetIfChanged(ref _subsonicPort, value);
    }

    public string SubsonicUsername
    {
        get => _subsonicUsername;
        set => this.RaiseAndSetIfChanged(ref _subsonicUsername, value);
    }

    public string SubsonicPassword
    {
        get => _subsonicPassword;
        set => this.RaiseAndSetIfChanged(ref _subsonicPassword, value);
    }

    public string SubsonicApiKey
    {
        get => _subsonicApiKey;
        set => this.RaiseAndSetIfChanged(ref _subsonicApiKey, value);
    }

    public string SubsonicStatus
    {
        get => _subsonicStatus;
        set => this.RaiseAndSetIfChanged(ref _subsonicStatus, value);
    }

    public ReactiveCommand<Unit, Unit> ApplySubsonicCommand { get; }

    public ReactiveCommand<Unit, Unit> GenerateApiKeyCommand { get; }

    public void Initialise()
    {
        _messageBus.Publish(new SubsonicServerStateRequestedEvent());
    }

    private void ApplySubsonic()
    {
        _messageBus.Publish(new SubsonicServerSettingsChangedEvent(
            _subsonicEnabled, _subsonicPort, _subsonicUsername, _subsonicPassword, _subsonicApiKey));
        SubsonicStatus = _subsonicEnabled ? "Applying…" : "Stopping…";
    }

    // Generates a fresh key into the box; the user clicks Apply to persist it and paste it into the
    // client. A dashless guid pair gives a 64-hex-char key with no separators clients might choke on.
    private void GenerateApiKey()
    {
        SubsonicApiKey = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
    }

    private void OnServerStateChanged(SubsonicServerStateChangedEvent e)
    {
        SubsonicStatus = e.State switch
        {
            SubsonicServerState.Running => $"Running on port {_subsonicPort}",
            SubsonicServerState.Stopped => "Stopped",
            SubsonicServerState.Starting => "Starting…",
            SubsonicServerState.Failed => $"Failed: {e.ErrorMessage}",
            _ => string.Empty
        };
    }
}