// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Windows.Input;
using Audora.Core.MessageBus;
using Audora.UI;
using Audora.UI.Editors;
using Material.Icons;
using ReactiveUI;
using Ripper.Plugin.Events;
using Ripper.Plugin.Formats;

namespace Ripper.Plugin.Editor;

public class EncodingProfilesEditorViewModel : EditorViewModel
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IReadOnlyList<IEncodingFormatDescriptor> _descriptors;
    private readonly IEncodingProfileService _service;
    private IEncodingFormatDescriptor _selectedDescriptor;
    private IFormatSettingsViewModel? _currentSettings;

    public EncodingProfilesEditorViewModel(
        IEncodingProfileService service,
        IMemoryMessageBus messageBus,
        IEnumerable<IEncodingFormatDescriptor> descriptors)
    {
        _service = service;
        _messageBus = messageBus;
        _descriptors = descriptors.ToList();

        Profiles = [];
        _selectedDescriptor = _descriptors[0];
        _currentSettings = _selectedDescriptor.CreateDefaultViewModel();

        FormatItems = BuildFormatItems();
        FormatItems[0].IsSelected = true;

        AddCommand = ReactiveCommand.CreateFromTask(AddProfileAsync);
        SaveCommand = ReactiveCommand.CreateFromTask(SaveProfileAsync);
        DeleteCommand = ReactiveCommand.CreateFromTask(DeleteProfileAsync);
    }

    public override MaterialIconKind Icon => MaterialIconKind.SwapHorizontalBold;
    public override string FriendlyName => "Encoding Profiles";
    public override string EditorName => "EncodingProfiles";
    public override bool Resizable => true;
    public override double MinWidth => 610;

    public IReadOnlyList<IEncodingFormatDescriptor> AvailableFormats => _descriptors;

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
                CurrentSettings = value.CreateDefaultViewModel();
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

    public override Task InitialiseAsync() => LoadProfilesAsync();

    private async Task LoadProfilesAsync()
    {
        var profiles = await _service.GetAllAsync();
        Profiles.Clear();
        foreach (var p in profiles)
            Profiles.Add(p);

        SelectedProfile = Profiles.FirstOrDefault();
    }

    private async Task AddProfileAsync()
    {
        var descriptor = _descriptors[0];
        var added = await _service.AddAsync("New Profile", descriptor.Format, descriptor.CreateDefaultData());
        Profiles.Add(added);
        SelectedProfile = added;
        _messageBus.Publish(new EncodingProfilesChangedEvent());
    }

    private async Task SaveProfileAsync()
    {
        if (SelectedProfile is null || string.IsNullOrWhiteSpace(EditName) || _currentSettings is null)
            return;

        SelectedProfile.Name = EditName;
        SelectedProfile.Format = _selectedDescriptor.Format;
        SelectedProfile.Data = _selectedDescriptor.SerializeViewModel(_currentSettings);

        await _service.UpdateAsync(SelectedProfile);

        var savedId = SelectedProfile.Id;
        var profiles = await _service.GetAllAsync();
        Profiles.Clear();
        foreach (var p in profiles)
            Profiles.Add(p);

        SelectedProfile = Profiles.FirstOrDefault(p => p.Id == savedId);
        _messageBus.Publish(new EncodingProfilesChangedEvent());
    }

    private async Task DeleteProfileAsync()
    {
        if (SelectedProfile is null)
            return;

        await _service.DeleteAsync(SelectedProfile.Id);
        Profiles.Remove(SelectedProfile);
        SelectedProfile = Profiles.FirstOrDefault();
        _messageBus.Publish(new EncodingProfilesChangedEvent());
    }

    private void LoadSettingsFromProfile(EncodingProfileItem profile)
    {
        var descriptor = _descriptors.FirstOrDefault(d => d.Format == profile.Format)
                         ?? _descriptors[0];
        _selectedDescriptor = descriptor;
        this.RaisePropertyChanged(nameof(SelectedDescriptor));
        SyncFormatItems(descriptor);

        var vm = descriptor.CreateDefaultViewModel();
        descriptor.PopulateViewModel(vm, profile.Data);
        CurrentSettings = vm;
    }

    private IReadOnlyList<FormatSelectorItemViewModel> BuildFormatItems()
    {
        var count = _descriptors.Count;
        return _descriptors.Select((d, i) =>
            new FormatSelectorItemViewModel(
                d,
                desc => SelectedDescriptor = desc,
                isFirst: i == 0,
                isLast: i == count - 1))
            .ToList();
    }

    private void SyncFormatItems(IEncodingFormatDescriptor selected)
    {
        foreach (var item in FormatItems)
            item.IsSelected = item.Descriptor == selected;
    }
}
