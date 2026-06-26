// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive.Linq;
using System.Text;
using System.Windows.Input;
using AudioTransformation.Plugin.Encoding.Formats.Aac;
using AudioTransformation.Plugin.Encoding.Formats.Flac;
using AudioTransformation.Plugin.Encoding.Formats.Mp3;
using AudioTransformation.Plugin.Encoding.Formats.Ogg;
using AudioTransformation.Plugin.Events;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Aurena.UI.Editors;
using Aurena.UI.Extensions;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;

namespace AudioTransformation.Plugin.Encoding;

internal class EncodingProfilesEditorViewModel : EditorViewModel
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IEncodingProfileService _service;
    private IFormatSettingsViewModel? _currentSettings;
    private IEncodingFormatDescriptor _selectedDescriptor;

    public EncodingProfilesEditorViewModel(
        IEncodingProfileService service,
        IMemoryMessageBus messageBus,
        IEnumerable<IEncodingFormatDescriptor> descriptors)
    {
        _service = service;
        _messageBus = messageBus;
        AvailableFormats = descriptors.ToList();

        Profiles = [];
        _selectedDescriptor = AvailableFormats[0];
        _currentSettings = _selectedDescriptor.CreateDefaultViewModel();

        FormatItems = BuildFormatItems();
        FormatItems[0].IsSelected = true;

        var hasSelection = this.WhenAnyValue(vm => vm.SelectedProfile).Select(profile => profile is not null);

        AddCommand = ReactiveCommand.CreateFromTask(AddProfileAsync);
        SaveCommand = ReactiveCommand.CreateFromTask(SaveProfileAsync, hasSelection);
        DeleteCommand = ReactiveCommand.CreateFromTask(DeleteProfileAsync, hasSelection);
        SuggestNameCommand = ReactiveCommand.Create(SuggestName);
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.ArrowsLeftRight;
    public override string FriendlyName => "Encoding Profiles";
    public override string EditorName => "EncodingProfiles";
    public override bool Resizable => true;
    public override double MinWidth => 610;

    public IReadOnlyList<IEncodingFormatDescriptor> AvailableFormats { get; }

    public IReadOnlyList<FormatSelectorItemViewModel> FormatItems { get; }

    public ObservableCollection<EncodingProfileItem> Profiles { get; }

    public EncodingProfileItem? SelectedProfile
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            if (value is not null)
            {
                EditName = value.Name;
                LoadSettingsFromProfile(value);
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

    public IEncodingFormatDescriptor SelectedDescriptor
    {
        get => _selectedDescriptor;
        set
        {
            var changed = !ReferenceEquals(_selectedDescriptor, value);
            this.RaiseAndSetIfChanged(ref _selectedDescriptor, value);
            // Only create a new settings VM when the descriptor genuinely changes.
            // When LoadSettingsFromProfile pre-sets the backing field and then SyncFormatItems
            // calls back into this setter with the same reference, we must not overwrite the
            // fully-populated VM that LoadSettingsFromProfile is about to assign.
            if (changed)
            {
                CurrentSettings = value.CreateDefaultViewModel();
            }

            SyncFormatItems(value);
        }
    }

    public IFormatSettingsViewModel? CurrentSettings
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
    public ICommand SuggestNameCommand { get; }

    public override Task InitialiseAsync()
        => LoadProfilesAsync();

    private async Task LoadProfilesAsync()
    {
        var profiles = await _service.GetAllAsync();
        Profiles.ReplaceWith(profiles);

        SelectedProfile = Profiles.FirstOrDefault();
    }

    private async Task AddProfileAsync()
    {
        var descriptor = _selectedDescriptor;
        var settings = _currentSettings ?? descriptor.CreateDefaultViewModel();
        var data = descriptor.SerializeViewModel(settings);
        var name = string.IsNullOrWhiteSpace(EditName)
            ? BuildSuggestedName(descriptor, settings)
            : EditName;
        var added = await _service.AddAsync(name, descriptor.Format, data);
        Profiles.Add(added);
        SelectedProfile = added;
        _messageBus.Publish(new EncodingProfilesChangedEvent());
    }

    private async Task SaveProfileAsync()
    {
        if (SelectedProfile is null || string.IsNullOrWhiteSpace(EditName) || _currentSettings is null)
        {
            return;
        }

        SelectedProfile.Name = EditName;
        SelectedProfile.Format = _selectedDescriptor.Format;
        SelectedProfile.Data = _selectedDescriptor.SerializeViewModel(_currentSettings);

        await _service.UpdateAsync(SelectedProfile);

        var savedId = SelectedProfile.Id;
        var profiles = await _service.GetAllAsync();
        Profiles.ReplaceWith(profiles);

        SelectedProfile = Profiles.FirstOrDefault(p => p.Id == savedId);
        _messageBus.Publish(new EncodingProfilesChangedEvent());
    }

    private async Task DeleteProfileAsync()
    {
        if (SelectedProfile is null)
        {
            return;
        }

        var index = Profiles.IndexOf(SelectedProfile);
        await _service.DeleteAsync(SelectedProfile.Id);
        Profiles.Remove(SelectedProfile);

        SelectedProfile = Profiles.Count == 0
            ? null
            : Profiles[Math.Max(0, index - 1)];

        _messageBus.Publish(new EncodingProfilesChangedEvent());
    }

    private void SuggestName()
    {
        if (_currentSettings is null)
        {
            return;
        }

        EditName = BuildSuggestedName(_selectedDescriptor, _currentSettings);
    }

    private static string BuildSuggestedName(IEncodingFormatDescriptor descriptor, IFormatSettingsViewModel settings)
    {
        var sb = new StringBuilder(descriptor.DisplayName);
        sb.Append(' ');

        switch (settings)
        {
            case Mp3SettingsViewModel mp3:
                switch (mp3.Mode)
                {
                    case Mp3Mode.CBR:
                        sb.Append($"{mp3.CbrBitrate}kbps CBR");
                        break;
                    case Mp3Mode.VBR:
                        sb.Append($"VBR Q{mp3.VbrQuality}");
                        AppendMinMax(sb, mp3.VbrMinBitrate, mp3.VbrMaxBitrate);
                        break;
                    case Mp3Mode.ABR:
                        sb.Append($"{mp3.AbrMeanBitrate}kbps ABR");
                        AppendMinMax(sb, mp3.VbrMinBitrate, mp3.VbrMaxBitrate);
                        break;
                }

                if (mp3.EngineQuality != Mp3EncodingEngineQuality.Standard)
                {
                    sb.Append($" ({mp3.EngineQuality})");
                }

                break;

            case AacSettingsViewModel aac:
                if (aac.RateControl == AacRateControl.CBR)
                {
                    sb.Append($"{aac.Bitrate}kbps CBR");
                }
                else
                {
                    sb.Append($"VBR Preset {aac.VbrPreset}");
                    if (aac.PeakBitrate > 0)
                    {
                        sb.Append($" Peak {aac.PeakBitrate}kbps");
                    }
                }

                break;

            case FlacSettingsViewModel flac:
                sb.Append($"Level {flac.CompressionLevel}");
                break;

            case OggSettingsViewModel ogg:
                if (ogg.Mode == OggMode.Quality)
                {
                    sb.Append($"Q{ogg.Quality}");
                }
                else
                {
                    sb.Append($"{ogg.TargetBitrate}kbps");
                    AppendMinMax(sb, ogg.MinBitrate, ogg.MaxBitrate);
                }

                break;

            default:
                // Trim the trailing space we added above for the fallback case.
                sb.Length--;
                break;
        }

        return sb.ToString();
    }

    private static void AppendMinMax(StringBuilder sb, int min, int max)
    {
        if (min > 0 && max > 0)
        {
            sb.Append($" ({min}-{max}kbps)");
        }
        else if (min > 0)
        {
            sb.Append($" (min {min}kbps)");
        }
        else if (max > 0)
        {
            sb.Append($" (max {max}kbps)");
        }
    }

    private void LoadSettingsFromProfile(EncodingProfileItem profile)
    {
        var descriptor = AvailableFormats.FirstOrDefault(d => d.Format == profile.Format)
                         ?? AvailableFormats[0];
        _selectedDescriptor = descriptor;
        this.RaisePropertyChanged(nameof(SelectedDescriptor));
        SyncFormatItems(descriptor);

        var vm = descriptor.CreateDefaultViewModel();
        descriptor.PopulateViewModel(vm, profile.Data);
        CurrentSettings = vm;
    }

    private IReadOnlyList<FormatSelectorItemViewModel> BuildFormatItems()
    {
        var count = AvailableFormats.Count;
        return AvailableFormats.Select((d, i) =>
                new FormatSelectorItemViewModel(
                    d,
                    desc => SelectedDescriptor = desc,
                    i == 0,
                    i == count - 1))
            .ToList();
    }

    private void SyncFormatItems(IEncodingFormatDescriptor selected)
    {
        foreach (var item in FormatItems)
        {
            item.IsSelected = item.Descriptor == selected;
        }
    }
}