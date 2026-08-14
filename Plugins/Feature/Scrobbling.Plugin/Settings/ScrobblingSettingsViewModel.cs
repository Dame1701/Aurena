// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Reactive;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Aurena.UI.Editors;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;
using Scrobbling.Plugin.Events;
using Scrobbling.Plugin.Scrobbling;
using Scrobbling.Plugin.Scrobbling.LastFm;
using Scrobbling.Plugin.Settings;

namespace Scrobbling.Plugin;

// One settings section fronting two independent services (ListenBrainz + Last.fm), each shown in its own
// GroupBox. The section auto-saves: every settings-bearing setter, and each connect/disconnect, publishes the
// combined changed-event so one service's edit never clobbers the other's persisted state.
internal sealed class ScrobblingSettingsViewModel : ViewModelBase, ISettingsSection
{
    private readonly LastFmConnector _lastFmConnector;
    private readonly ListenBrainzScrobbler _listenBrainz;
    private readonly IMemoryMessageBus _messageBus;
    private bool _isTokenVisible;

    private bool _lastFmEnabled;
    private string? _lastFmSessionKey;
    private string? _lastFmUsername;
    private string _listenBrainzApiRoot;

    private bool _listenBrainzEnabled;
    private string _listenBrainzToken;

    public ScrobblingSettingsViewModel(IMemoryMessageBus messageBus, ListenBrainzScrobbler listenBrainz,
        LastFmConnector lastFmConnector, ScrobblingSettings settings)
        : base(messageBus: messageBus)
    {
        _messageBus = messageBus;
        _listenBrainz = listenBrainz;
        _lastFmConnector = lastFmConnector;

        _listenBrainzEnabled = settings.ListenBrainzEnabled;
        _listenBrainzToken = settings.ListenBrainzToken ?? string.Empty;
        _listenBrainzApiRoot = settings.ListenBrainzApiRoot;

        _lastFmEnabled = settings.LastFmEnabled;
        _lastFmSessionKey = settings.LastFmSessionKey;
        _lastFmUsername = settings.LastFmUsername;

        TestConnectionCommand = ReactiveCommand.CreateFromTask(TestListenBrainzAsync);
        ToggleTokenVisibilityCommand = ReactiveCommand.Create(() => IsTokenVisible = !IsTokenVisible);
        ConnectLastFmCommand = ReactiveCommand.CreateFromTask(ConnectLastFmAsync);
        DisconnectLastFmCommand = ReactiveCommand.Create(DisconnectLastFm);

        LastFmStatus = _lastFmSessionKey is not null ? $"Connected as {_lastFmUsername}" : string.Empty;

        SubscribeOnUi<ScrobbleFlushStatusEvent>(OnFlushStatus);
    }

    // ── ListenBrainz ──

    public bool ListenBrainzEnabled
    {
        get => _listenBrainzEnabled;
        set
        {
            this.RaiseAndSetIfChanged(ref _listenBrainzEnabled, value);
            Persist();
        }
    }

    public string ListenBrainzToken
    {
        get => _listenBrainzToken;
        set
        {
            this.RaiseAndSetIfChanged(ref _listenBrainzToken, value);
            Persist();
        }
    }

    public string ListenBrainzApiRoot
    {
        get => _listenBrainzApiRoot;
        set
        {
            this.RaiseAndSetIfChanged(ref _listenBrainzApiRoot, value);
            Persist();
        }
    }

    public bool IsTokenVisible
    {
        get => _isTokenVisible;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isTokenVisible, value);
            this.RaisePropertyChanged(nameof(TokenChar));
            this.RaisePropertyChanged(nameof(TokenVisibilityIconKind));
        }
    }

    public char TokenChar => _isTokenVisible ? '\0' : '•';

    public IconDescriptor TokenVisibilityIconKind =>
        _isTokenVisible ? PackIconPhosphorIconsKind.EyeSlash : PackIconPhosphorIconsKind.Eye;

    public string ListenBrainzStatus
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    // ── Last.fm ──

    public bool LastFmEnabled
    {
        get => _lastFmEnabled;
        set
        {
            this.RaiseAndSetIfChanged(ref _lastFmEnabled, value);
            Persist();
        }
    }

    public bool IsLastFmConnected => !string.IsNullOrWhiteSpace(_lastFmSessionKey);

    public string LastFmStatus
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool IsLastFmConnecting
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // ── Shared ──

    // The last-scrobbled / queue line (across both services), shown in the accent colour.
    public string LastScrobbledStatus
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public ReactiveCommand<Unit, Unit> TestConnectionCommand { get; }
    public ReactiveCommand<Unit, bool> ToggleTokenVisibilityCommand { get; }
    public ReactiveCommand<Unit, Unit> ConnectLastFmCommand { get; }
    public ReactiveCommand<Unit, Unit> DisconnectLastFmCommand { get; }

    public SettingsSectionCategory Category => SettingsSectionCategory.Connectivity;

    // Sit above the server sections (Remote Web, Subsonic) in Servers & Sharing — scrobbling is the setting a
    // user reaches for most, so it leads rather than falling to the incidental by-name order.
    public int OrderInCategory => -1;

    public void Initialise()
    {
        // Validate ListenBrainz automatically on open so its "Connected as …" line appears without pressing
        // Test; ask the flush service for the current last-scrobbled time.
        if (_listenBrainzEnabled && !string.IsNullOrWhiteSpace(_listenBrainzToken))
        {
            TestConnectionCommand.Execute().Subscribe();
        }
        else
        {
            ListenBrainzStatus = string.Empty;
        }

        _messageBus.Publish(new ScrobbleStatusRequestedEvent());
    }

    private void Persist()
        => _messageBus.Publish(new ScrobblingSettingsChangedEvent(
            _listenBrainzEnabled, _listenBrainzToken.NullIfBlank(), NormaliseApiRoot(),
            _lastFmEnabled, _lastFmSessionKey, _lastFmUsername));

    private async Task TestListenBrainzAsync()
    {
        // Clear the line first, so pressing Test visibly re-checks rather than leaving the old status in place.
        ListenBrainzStatus = "Checking…";

        var user = await _listenBrainz.ValidateTokenAsync(_listenBrainzToken.Trim(), NormaliseApiRoot(),
            CancellationToken.None);

        ListenBrainzStatus = user is null
            ? "Could not validate token — check it and try again."
            : $"Connected as {user}";
    }

    private async Task ConnectLastFmAsync()
    {
        IsLastFmConnecting = true;
        LastFmStatus = "Waiting for approval in your browser…";
        try
        {
            var session = await _lastFmConnector.ConnectAsync(CancellationToken.None);
            if (session is { } s)
            {
                _lastFmSessionKey = s.Key;
                _lastFmUsername = s.Username;
                _lastFmEnabled = true;
                this.RaisePropertyChanged(nameof(LastFmEnabled));
                this.RaisePropertyChanged(nameof(IsLastFmConnected));
                LastFmStatus = $"Connected as {s.Username}";
                Persist();
            }
            else
            {
                LastFmStatus = "Could not connect — try again.";
            }
        }
        finally
        {
            IsLastFmConnecting = false;
        }
    }

    private void DisconnectLastFm()
    {
        _lastFmSessionKey = null;
        _lastFmUsername = null;
        this.RaisePropertyChanged(nameof(IsLastFmConnected));
        LastFmStatus = string.Empty;
        Persist();
    }

    private void OnFlushStatus(ScrobbleFlushStatusEvent e)
    {
        LastScrobbledStatus = e switch
        {
            { LastSuccessUtc: { } last } => $"Last scrobbled: {last.ToLocalTime():HH:mm}",
            { Pending: > 0 and var n } => $"{n} queued",
            _ => string.Empty
        };
    }

    private string NormaliseApiRoot()
        => string.IsNullOrWhiteSpace(_listenBrainzApiRoot)
            ? ScrobblingSettings.DefaultApiRoot
            : _listenBrainzApiRoot.Trim();
}