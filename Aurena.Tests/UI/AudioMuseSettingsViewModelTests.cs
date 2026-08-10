// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.UI.Editors;

namespace Aurena.Tests.UI;

// The AudioMuse section auto-saves. Persisting and verifying the connection used to be the same button;
// they are now separate — editing a field persists on change, and the Test button verifies the saved values
// without re-writing them.
public sealed class AudioMuseSettingsViewModelTests
{
    private readonly SyncBus _bus = new();

    private AudioMuseSettingsViewModel CreateViewModel(AudioMuseSettings? settings = null)
        => new(_bus, settings ?? new AudioMuseSettings(), new OllamaModelCatalog(), new ImmediateDispatcher());

    [Fact]
    public void EditingAField_PersistsImmediately()
    {
        var vm = CreateViewModel();

        vm.AudioMuseUrl = "http://localhost:8000";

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

        vm.AudioMuseEnabled = false;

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