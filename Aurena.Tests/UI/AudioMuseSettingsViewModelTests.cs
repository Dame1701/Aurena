// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.UI.Editors;

namespace Aurena.Tests.UI;

// The AudioMuse section holds edits until Save (the shared pattern across the networked sections, via
// NetworkedSettingsSectionViewModel): editing a field changes nothing on the bus, Save persists and then
// verifies, and toggling the section off persists the disabled state.
public sealed class AudioMuseSettingsViewModelTests
{
    private readonly SyncBus _bus = new();

    private AudioMuseSettingsViewModel CreateViewModel(AudioMuseSettings? settings = null)
        => new(_bus, settings ?? new AudioMuseSettings(), new OllamaModelCatalog(), new ImmediateDispatcher());

    [Fact]
    public void EditingAField_DoesNotPersistUntilSaved()
    {
        var vm = CreateViewModel();

        vm.AudioMuseUrl = "http://localhost:8000";

        Assert.Empty(_bus.Published.OfType<AudioMuseSettingsChangedEvent>());
    }

    [Fact]
    public void Save_PersistsEditedValues()
    {
        var vm = CreateViewModel();
        vm.AudioMuseUrl = "http://localhost:8000";

        vm.SaveCommand.Execute().Subscribe();

        var published = _bus.Published.OfType<AudioMuseSettingsChangedEvent>().Last();
        Assert.Equal("http://localhost:8000", published.Url);
    }

    [Fact]
    public void TurningTheFeatureOff_PersistsTheDisabledState()
    {
        var vm = CreateViewModel(new AudioMuseSettings
        {
            Enabled = true,
            Url = "http://localhost:8000"
        });

        vm.IsEnabled = false;

        var published = _bus.Published.OfType<AudioMuseSettingsChangedEvent>().Last();
        Assert.False(published.Enabled);
    }

    [Fact]
    public void Construction_DoesNotPersist()
    {
        _ = CreateViewModel(new AudioMuseSettings
        {
            Url = "http://localhost:8000"
        });

        Assert.Empty(_bus.Published);
    }
}