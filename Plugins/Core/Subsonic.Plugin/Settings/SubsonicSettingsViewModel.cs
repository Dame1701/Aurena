// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reactive;
using Aurena.Core.MessageBus;
using Aurena.Core.Streaming;
using Aurena.UI.Editors;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;
using Subsonic.Plugin.Events;

namespace Subsonic.Plugin;

// A streaming-format choice in the picker. Guid.Empty is the "None" row (serve the original file).
internal sealed record StreamingProfileOption(Guid Id, string Label);

internal sealed class SubsonicSettingsViewModel : NetworkedSettingsSectionViewModel
{

    private static readonly StreamingProfileOption NoneOption = new(Guid.Empty, "None (original format)");
    private readonly IMemoryMessageBus _messageBus;

    // Optional: absent when the audio-transformation plugin isn't loaded, in which case the streaming-format
    // row is hidden and no transcoding is offered. Injected as a collection so DI supplies an empty one
    // rather than failing to construct the view-model.
    private readonly IStreamTranscoder? _transcoder;
    private bool _isSubsonicApiKeyVisible;
    private bool _isSubsonicPasswordVisible;

    // The profile to reselect once the list has loaded (async): seeded from settings, updated on Save.
    private Guid _pendingProfileId;

    private string _subsonicApiKey;
    private string _subsonicPassword;
    private int _subsonicPort;
    private string _subsonicUsername;

    public SubsonicSettingsViewModel(
        IMemoryMessageBus messageBus, SubsonicSettings settings, IEnumerable<IStreamTranscoder> transcoders)
        : base(settings.Enabled, messageBus: messageBus)
    {
        _messageBus = messageBus;
        _transcoder = transcoders.FirstOrDefault();
        _subsonicPort = settings.Port;
        _subsonicUsername = settings.Username;
        _subsonicPassword = settings.Password;
        _subsonicApiKey = settings.ApiKey;

        StreamingProfiles.Add(NoneOption);
        SelectedStreamingProfile = NoneOption;
        _pendingProfileId = settings.StreamingProfileId;

        GenerateApiKeyCommand = ReactiveCommand.Create(GenerateApiKey);
        ToggleSubsonicPasswordVisibilityCommand =
            ReactiveCommand.Create(() => IsSubsonicPasswordVisible = !IsSubsonicPasswordVisible);
        ToggleSubsonicApiKeyVisibilityCommand =
            ReactiveCommand.Create(() => IsSubsonicApiKeyVisible = !IsSubsonicApiKeyVisible);
        LoadStreamingProfilesCommand = ReactiveCommand.CreateFromTask(LoadStreamingProfilesAsync);

        // Delivery marshalled to the UI thread: the handler rebuilds the checks list, which is UI-bound.
        SubscribeOnUi<SubsonicServerStateChangedEvent>(OnServerStateChanged);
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

    public bool IsSubsonicPasswordVisible
    {
        get => _isSubsonicPasswordVisible;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isSubsonicPasswordVisible, value);
            this.RaisePropertyChanged(nameof(SubsonicPasswordChar));
            this.RaisePropertyChanged(nameof(SubsonicPasswordVisibilityIconKind));
        }
    }

    public char SubsonicPasswordChar => _isSubsonicPasswordVisible ? '\0' : '•';

    public IconDescriptor SubsonicPasswordVisibilityIconKind =>
        _isSubsonicPasswordVisible ? PackIconPhosphorIconsKind.EyeSlash : PackIconPhosphorIconsKind.Eye;

    public bool IsSubsonicApiKeyVisible
    {
        get => _isSubsonicApiKeyVisible;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isSubsonicApiKeyVisible, value);
            this.RaisePropertyChanged(nameof(SubsonicApiKeyChar));
            this.RaisePropertyChanged(nameof(SubsonicApiKeyVisibilityIconKind));
        }
    }

    public char SubsonicApiKeyChar => _isSubsonicApiKeyVisible ? '\0' : '•';

    public IconDescriptor SubsonicApiKeyVisibilityIconKind =>
        _isSubsonicApiKeyVisible ? PackIconPhosphorIconsKind.EyeSlash : PackIconPhosphorIconsKind.Eye;

    // Whether to show the streaming-format row at all — only when a transcoder (the audio-transformation
    // plugin) is present to do the work.
    public bool StreamingSupported => _transcoder is not null;

    // The streaming-format choices: "None" plus one row per encoding profile, loaded on open.
    public ObservableCollection<StreamingProfileOption> StreamingProfiles { get; } = new();

    public StreamingProfileOption? SelectedStreamingProfile
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> GenerateApiKeyCommand { get; }

    public ReactiveCommand<Unit, bool> ToggleSubsonicPasswordVisibilityCommand { get; }

    public ReactiveCommand<Unit, bool> ToggleSubsonicApiKeyVisibilityCommand { get; }

    private ReactiveCommand<Unit, Unit> LoadStreamingProfilesCommand { get; }

    public override SettingsSectionCategory Category => SettingsSectionCategory.Connectivity;

    public override void Initialise()
    {
        // The profile list is independent of the server, so load it whether enabled or not; the base then
        // requests current server state (via PerformChecksAsync) while enabled to populate the checks.
        LoadStreamingProfilesCommand.Execute().Subscribe();
        base.Initialise();
    }

    private async Task LoadStreamingProfilesAsync()
    {
        if (_transcoder is null)
        {
            return;
        }

        var infos = await _transcoder.GetProfilesAsync();

        OnUi(() =>
        {
            StreamingProfiles.Clear();
            StreamingProfiles.Add(NoneOption);
            foreach (var info in infos)
            {
                StreamingProfiles.Add(new StreamingProfileOption(info.Id, $"{info.Name} ({info.Suffix})"));
            }

            // Reselect the persisted profile if it still exists; otherwise fall back to None.
            SelectedStreamingProfile =
                StreamingProfiles.FirstOrDefault(o => o.Id == _pendingProfileId) ?? NoneOption;
        });
    }

    // Persist: publish the settings-changed event (which restarts the server). The running server then pushes
    // its state back, rebuilding the checks — Save's verify step also asks for that state explicitly.
    protected override void Persist()
    {
        var profileId = SelectedStreamingProfile?.Id ?? Guid.Empty;
        _pendingProfileId = profileId;
        _messageBus.Publish(new SubsonicServerSettingsChangedEvent(
            IsEnabled, _subsonicPort, _subsonicUsername, _subsonicPassword, _subsonicApiKey, profileId));
    }

    // The server is push-based: ask it for its current state and let OnServerStateChanged rebuild the checks.
    protected override Task PerformChecksAsync()
    {
        _messageBus.Publish(new SubsonicServerStateRequestedEvent());
        return Task.CompletedTask;
    }

    // Generates a fresh key into the box; the user clicks Save to persist it and paste it into the
    // client. A dashless guid pair gives a 64-hex-char key with no separators clients might choke on.
    private void GenerateApiKey()
    {
        SubsonicApiKey = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
    }

    // Delivered on the UI thread (SubscribeOnUi). Rebuild the single server check from the pushed state.
    private void OnServerStateChanged(SubsonicServerStateChangedEvent e)
    {
        Checks.Clear();
        switch (e.State)
        {
            case SubsonicServerState.Starting:
                IsVerifying = true;
                break;
            case SubsonicServerState.Running:
                IsVerifying = false;
                Checks.Add(new VerificationCheck("Subsonic server", true, $"Running on port {_subsonicPort}"));
                break;
            case SubsonicServerState.Failed:
                IsVerifying = false;
                Checks.Add(new VerificationCheck("Subsonic server", false, $"Failed: {e.ErrorMessage}"));
                break;
            case SubsonicServerState.Stopped:
                IsVerifying = false;
                break;
        }
    }
}