// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using Audora.Core.MessageBus;
using Audora.UI.Editors;
using Audora.UI.Icons;
using Material.Icons;
using ReactiveUI;

namespace Podcast.Plugin.Settings;

public class PodcastSettingsEditorViewModel : EditorViewModel
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly PodcastSettings _settings;

    public PodcastSettingsEditorViewModel(IMemoryMessageBus messageBus, PodcastSettings settings)
    {
        _messageBus = messageBus;
        _settings = settings;

        ApiKey = settings.ApiKey;
        ApiSecret = settings.ApiSecret;
        RefreshIntervalMinutes = settings.RefreshIntervalMinutes;
        DownloadDirectory = settings.DownloadDirectory;
        AutoDownload = settings.AutoDownload;

        ApplyCommand = ReactiveCommand.Create(Apply);
    }

    public override IconDescriptor Icon => MaterialIconKind.Podcast;
    public override string FriendlyName => "Podcasts";
    public override string EditorName => "Podcasts";

    public string ApiKey
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string ApiSecret
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public int RefreshIntervalMinutes
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string DownloadDirectory
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool AutoDownload
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> ApplyCommand { get; }

    private void Apply()
    {
        _settings.ApiKey = ApiKey;
        _settings.ApiSecret = ApiSecret;
        _settings.RefreshIntervalMinutes = RefreshIntervalMinutes;
        _settings.DownloadDirectory = DownloadDirectory;
        _settings.AutoDownload = AutoDownload;

        _messageBus.Publish(new PodcastSettingsChangedEvent(
            ApiKey, ApiSecret, RefreshIntervalMinutes, DownloadDirectory, AutoDownload));
    }
}
