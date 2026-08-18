// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reactive;
using Aurena.Core.MessageBus;
using Aurena.Core.Streaming;
using Aurena.UI;
using Aurena.UI.Editors;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;
using Subsonic.Plugin.Events;

namespace Subsonic.Plugin;

// A streaming-format choice in the picker. Guid.Empty is the "None" row (serve the original file).
internal sealed record StreamingProfileOption(Guid Id, string Label);

internal class SubsonicSettingsViewModel : ViewModelBase, ISettingsSection
{

    private static readonly StreamingProfileOption NoneOption = new(Guid.Empty, "None (original format)");
    private readonly IMemoryMessageBus _messageBus;

    // Optional: absent when the audio-transformation plugin isn't loaded, in which case the streaming-format
    // row is hidden and no transcoding is offered. Injected as a collection so DI supplies an empty one
    // rather than failing to construct the view-model.
    private readonly IStreamTranscoder? _transcoder;
    private bool _isSubsonicApiKeyVisible;
    private bool _isSubsonicPasswordVisible;

    // The profile to reselect once the list has loaded (async): seeded from settings, updated on Apply.
    private Guid _pendingProfileId;

    private string _subsonicApiKey;
    private bool _subsonicEnabled;
    private string _subsonicPassword;
    private int _subsonicPort;
    private string _subsonicUsername;

    public SubsonicSettingsViewModel(
        IMemoryMessageBus messageBus, SubsonicSettings settings, IEnumerable<IStreamTranscoder> transcoders)
    {
        _messageBus = messageBus;
        _transcoder = transcoders.FirstOrDefault();
        _subsonicEnabled = settings.Enabled;
        _subsonicPort = settings.Port;
        _subsonicUsername = settings.Username;
        _subsonicPassword = settings.Password;
        _subsonicApiKey = settings.ApiKey;

        StreamingProfiles.Add(NoneOption);
        SelectedStreamingProfile = NoneOption;
        _pendingProfileId = settings.StreamingProfileId;

        ApplySubsonicCommand = ReactiveCommand.Create(ApplySubsonic);
        GenerateApiKeyCommand = ReactiveCommand.Create(GenerateApiKey);
        ToggleSubsonicPasswordVisibilityCommand =
            ReactiveCommand.Create(() => IsSubsonicPasswordVisible = !IsSubsonicPasswordVisible);
        ToggleSubsonicApiKeyVisibilityCommand =
            ReactiveCommand.Create(() => IsSubsonicApiKeyVisible = !IsSubsonicApiKeyVisible);
        LoadStreamingProfilesCommand = ReactiveCommand.CreateFromTask(LoadStreamingProfilesAsync);

        messageBus.Subscribe<SubsonicServerStateChangedEvent>(OnServerStateChanged);
    }

    public bool SubsonicEnabled
    {
        get => _subsonicEnabled;
        set
        {
            this.RaiseAndSetIfChanged(ref _subsonicEnabled, value);
            // Toggling off greys out the Apply button with the rest of the section, so persist (and stop
            // the server) immediately — otherwise the disabled state could never be applied.
            OnFeatureToggled(value, ApplySubsonicCommand);
        }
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

    public string SubsonicStatus
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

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

    public ReactiveCommand<Unit, Unit> ApplySubsonicCommand { get; }

    public ReactiveCommand<Unit, Unit> GenerateApiKeyCommand { get; }

    public ReactiveCommand<Unit, bool> ToggleSubsonicPasswordVisibilityCommand { get; }

    public ReactiveCommand<Unit, bool> ToggleSubsonicApiKeyVisibilityCommand { get; }

    private ReactiveCommand<Unit, Unit> LoadStreamingProfilesCommand { get; }

    public SettingsSectionCategory Category => SettingsSectionCategory.Connectivity;

    public void Initialise()
    {
        _messageBus.Publish(new SubsonicServerStateRequestedEvent());
        LoadStreamingProfilesCommand.Execute().Subscribe();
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

    private void ApplySubsonic()
    {
        var profileId = SelectedStreamingProfile?.Id ?? Guid.Empty;
        _pendingProfileId = profileId;
        _messageBus.Publish(new SubsonicServerSettingsChangedEvent(
            _subsonicEnabled, _subsonicPort, _subsonicUsername, _subsonicPassword, _subsonicApiKey, profileId));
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