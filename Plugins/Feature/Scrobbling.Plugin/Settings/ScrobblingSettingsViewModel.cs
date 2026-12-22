// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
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
// GroupBox. It reuses the shared networked-section vocabulary — the connection-check list (VerificationCheck /
// ConnectionChecksList) for status, and ListenBrainz holds its edits until Save (persist-then-verify) like the
// other sections. Last.fm has no editable fields: it authorises over browser OAuth, so it keeps Connect /
// Disconnect and just reports its state as a check. The combined changed-event still carries both services'
// state so one service's edit never clobbers the other's persisted state.
internal sealed class ScrobblingSettingsViewModel : ViewModelBase, ISettingsSection
{
    private readonly LastFmConnector _lastFmConnector;
    private readonly ListenBrainzScrobbler _listenBrainz;
    private readonly IMemoryMessageBus _messageBus;
    private readonly ReactiveCommand<Unit, Unit> _verifyListenBrainzCommand;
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

        SaveListenBrainzCommand = ReactiveCommand.CreateFromTask(SaveListenBrainzAsync);
        _verifyListenBrainzCommand = ReactiveCommand.CreateFromTask(VerifyListenBrainzAsync);
        ToggleTokenVisibilityCommand = ReactiveCommand.Create(() => IsTokenVisible = !IsTokenVisible);
        ConnectLastFmCommand = ReactiveCommand.CreateFromTask(ConnectLastFmAsync);
        DisconnectLastFmCommand = ReactiveCommand.Create(DisconnectLastFm);

        SubscribeOnUi<ScrobbleFlushStatusEvent>(OnFlushStatus);
    }

    // ── ListenBrainz ──

    public bool ListenBrainzEnabled
    {
        get => _listenBrainzEnabled;
        set
        {
            this.RaiseAndSetIfChanged(ref _listenBrainzEnabled, value);
            // Toggling off greys out the Save button with the rest of the sub-panel, so persist the disabled
            // state immediately (Save clears the stale checks then); switching on verifies without a Save.
            OnFeatureToggled(value, SaveListenBrainzCommand,
                () => _verifyListenBrainzCommand.Execute().Subscribe());
        }
    }

    public string ListenBrainzToken
    {
        get => _listenBrainzToken;
        set => this.RaiseAndSetIfChanged(ref _listenBrainzToken, value);
    }

    public string ListenBrainzApiRoot
    {
        get => _listenBrainzApiRoot;
        set => this.RaiseAndSetIfChanged(ref _listenBrainzApiRoot, value);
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

    public ObservableCollection<VerificationCheck> ListenBrainzChecks { get; } = [];

    public bool ListenBrainzVerifying
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // ── Last.fm ──

    public bool LastFmEnabled
    {
        get => _lastFmEnabled;
        set
        {
            this.RaiseAndSetIfChanged(ref _lastFmEnabled, value);
            // Last.fm has no editable fields to Save, so the toggle persists immediately.
            Persist();
        }
    }

    public bool IsLastFmConnected => !string.IsNullOrWhiteSpace(_lastFmSessionKey);

    public ObservableCollection<VerificationCheck> LastFmChecks { get; } = [];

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

    public ReactiveCommand<Unit, Unit> SaveListenBrainzCommand { get; }
    public ReactiveCommand<Unit, bool> ToggleTokenVisibilityCommand { get; }
    public ReactiveCommand<Unit, Unit> ConnectLastFmCommand { get; }
    public ReactiveCommand<Unit, Unit> DisconnectLastFmCommand { get; }

    public SettingsSectionCategory Category => SettingsSectionCategory.Connectivity;

    // Sit above the server sections (Remote Web, Subsonic) in Servers & Sharing — scrobbling is the setting a
    // user reaches for most, so it leads rather than falling to the incidental by-name order.
    public int OrderInCategory => -1;

    public void Initialise()
    {
        // Validate ListenBrainz automatically on open so its "Connected as …" check appears without a Save.
        if (_listenBrainzEnabled && !string.IsNullOrWhiteSpace(_listenBrainzToken))
        {
            _verifyListenBrainzCommand.Execute().Subscribe();
        }
        else
        {
            ClearListenBrainzChecks();
        }

        // Reflect any existing Last.fm session as a check.
        if (IsLastFmConnected)
        {
            SetLastFmCheck(true, $"Connected as {_lastFmUsername}");
        }
        else
        {
            ClearLastFmChecks();
        }

        _messageBus.Publish(new ScrobbleStatusRequestedEvent());
    }

    private void Persist()
        => _messageBus.Publish(new ScrobblingSettingsChangedEvent(
            _listenBrainzEnabled, _listenBrainzToken.NullIfBlank(), NormaliseApiRoot(),
            _lastFmEnabled, _lastFmSessionKey, _lastFmUsername));

    // ListenBrainz Save: persist the edited token/server, then verify. Disabled or tokenless: nothing to
    // verify, so clear the checks.
    private async Task SaveListenBrainzAsync()
    {
        Persist();
        if (!_listenBrainzEnabled || string.IsNullOrWhiteSpace(_listenBrainzToken))
        {
            ClearListenBrainzChecks();
            return;
        }

        await VerifyListenBrainzAsync();
    }

    private async Task VerifyListenBrainzAsync()
    {
        OnUi(() =>
        {
            ListenBrainzChecks.Clear();
            ListenBrainzVerifying = true;
        });

        try
        {
            var user = await _listenBrainz.ValidateTokenAsync(_listenBrainzToken.Trim(), NormaliseApiRoot(),
                CancellationToken.None);

            SetListenBrainzCheck(user is not null,
                user is null ? "Could not validate token — check it and try again." : $"Connected as {user}");
        }
        finally
        {
            OnUi(() => ListenBrainzVerifying = false);
        }
    }

    private async Task ConnectLastFmAsync()
    {
        IsLastFmConnecting = true;
        ClearLastFmChecks();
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
                SetLastFmCheck(true, $"Connected as {s.Username}");
                Persist();
            }
            else
            {
                SetLastFmCheck(false, "Could not connect — try again.");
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
        ClearLastFmChecks();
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

    private void SetListenBrainzCheck(bool passed, string detail)
        => OnUi(() =>
        {
            ListenBrainzChecks.Clear();
            ListenBrainzChecks.Add(new VerificationCheck("ListenBrainz", passed, detail));
        });

    private void ClearListenBrainzChecks() => OnUi(() => ListenBrainzChecks.Clear());

    private void SetLastFmCheck(bool passed, string detail)
        => OnUi(() =>
        {
            LastFmChecks.Clear();
            LastFmChecks.Add(new VerificationCheck("Last.fm", passed, detail));
        });

    private void ClearLastFmChecks() => OnUi(() => LastFmChecks.Clear());

    private string NormaliseApiRoot()
        => string.IsNullOrWhiteSpace(_listenBrainzApiRoot)
            ? ScrobblingSettings.DefaultApiRoot
            : _listenBrainzApiRoot.Trim();
}