// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Text.Json;
using System.Windows.Input;
using Audora.Core.MessageBus;
using Audora.UI;
using Audora.UI.Editors;
using Material.Icons;
using ReactiveUI;
using Ripper.Plugin.Events;
using Ripper.Plugin.Models;

namespace Ripper.Plugin.Editor;

public class EncodingProfilesEditorViewModel : EditorViewModel
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IEncodingProfileService _service;
    private ReactiveObject? _currentSettings;
    private EncodingFormat _selectedFormat = EncodingFormat.Mp3;

    public EncodingProfilesEditorViewModel(IEncodingProfileService service, IMemoryMessageBus messageBus)
    {
        _service = service;
        _messageBus = messageBus;

        Profiles = [];
        Mp3Settings = new Mp3SettingsViewModel();
        FlacSettings = new FlacSettingsViewModel();
        _currentSettings = Mp3Settings;

        AddCommand = ReactiveCommand.CreateFromTask(AddProfileAsync);
        SaveCommand = ReactiveCommand.CreateFromTask(SaveProfileAsync);
        DeleteCommand = ReactiveCommand.CreateFromTask(DeleteProfileAsync);
    }

    public override MaterialIconKind Icon => MaterialIconKind.SwapHorizontalBold;
    public override string FriendlyName => "Encoding Profiles";
    public override string EditorName => "EncodingProfiles";
    
    public override bool Resizable => true;

    public ObservableCollection<EncodingProfileItem> Profiles { get; }

    public Mp3SettingsViewModel Mp3Settings { get; }
    public FlacSettingsViewModel FlacSettings { get; }

    public EncodingProfileItem? SelectedProfile
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            if (value is not null)
            {
                EditName = value.Name;
                SelectedFormat = value.Format;
                LoadSettingsFromData(value);
                IsEditing = true;
            }
            else
            {
                IsEditing = false;
            }
        }
    }

    public string EditName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public EncodingFormat SelectedFormat
    {
        get => _selectedFormat;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedFormat, value);
            CurrentSettings = value == EncodingFormat.Mp3 ? Mp3Settings : FlacSettings;
            this.RaisePropertyChanged(nameof(IsMp3Selected));
            this.RaisePropertyChanged(nameof(IsFlacSelected));
        }
    }

    public bool IsMp3Selected
    {
        get => _selectedFormat == EncodingFormat.Mp3;
        set
        {
            if (value)
            {
                SelectedFormat = EncodingFormat.Mp3;
            }
        }
    }

    public bool IsFlacSelected
    {
        get => _selectedFormat == EncodingFormat.Flac;
        set
        {
            if (value)
            {
                SelectedFormat = EncodingFormat.Flac;
            }
        }
    }

    public ReactiveObject? CurrentSettings
    {
        get => _currentSettings;
        private set => this.RaiseAndSetIfChanged(ref _currentSettings, value);
    }

    public bool IsEditing
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ICommand AddCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand DeleteCommand { get; }

    public override Task InitialiseAsync()
    {
        return LoadProfilesAsync();
    }

    private async Task LoadProfilesAsync()
    {
        var profiles = await _service.GetAllAsync();
        Profiles.Clear();
        foreach (var p in profiles)
        {
            Profiles.Add(p);
        }

        SelectedProfile = Profiles.FirstOrDefault();
    }

    private async Task AddProfileAsync()
    {
        var data = JsonSerializer.Serialize(new Mp3ProfileSettings());
        var added = await _service.AddAsync("New Profile", EncodingFormat.Mp3, data);
        Profiles.Add(added);
        SelectedProfile = added;
        _messageBus.Publish(new EncodingProfilesChangedEvent());
    }

    private async Task SaveProfileAsync()
    {
        if (SelectedProfile is null || string.IsNullOrWhiteSpace(EditName))
        {
            return;
        }

        SelectedProfile.Name = EditName;
        SelectedProfile.Format = SelectedFormat;
        SelectedProfile.Data = BuildSettingsData();

        await _service.UpdateAsync(SelectedProfile);

        var savedId = SelectedProfile.Id;
        var profiles = await _service.GetAllAsync();
        Profiles.Clear();
        foreach (var p in profiles)
        {
            Profiles.Add(p);
        }

        SelectedProfile = Profiles.FirstOrDefault(p => p.Id == savedId);
        _messageBus.Publish(new EncodingProfilesChangedEvent());
    }

    private async Task DeleteProfileAsync()
    {
        if (SelectedProfile is null)
        {
            return;
        }

        await _service.DeleteAsync(SelectedProfile.Id);
        Profiles.Remove(SelectedProfile);
        SelectedProfile = Profiles.FirstOrDefault();
        _messageBus.Publish(new EncodingProfilesChangedEvent());
    }

    private void LoadSettingsFromData(EncodingProfileItem profile)
    {
        if (profile.Format == EncodingFormat.Mp3)
        {
            var settings = string.IsNullOrEmpty(profile.Data)
                ? new Mp3ProfileSettings()
                : JsonSerializer.Deserialize<Mp3ProfileSettings>(profile.Data) ?? new Mp3ProfileSettings();
            Mp3Settings.Bitrate = settings.Bitrate;
            CurrentSettings = Mp3Settings;
        }
        else
        {
            var settings = string.IsNullOrEmpty(profile.Data)
                ? new FlacProfileSettings()
                : JsonSerializer.Deserialize<FlacProfileSettings>(profile.Data) ?? new FlacProfileSettings();
            FlacSettings.CompressionLevel = settings.CompressionLevel;
            CurrentSettings = FlacSettings;
        }
    }

    private string BuildSettingsData()
    {
        return SelectedFormat == EncodingFormat.Mp3
            ? JsonSerializer.Serialize(new Mp3ProfileSettings { Bitrate = Mp3Settings.Bitrate })
            : JsonSerializer.Serialize(new FlacProfileSettings { CompressionLevel = FlacSettings.CompressionLevel });
    }
}