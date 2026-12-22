// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MessageBus;
using Aurena.Core.Playback;
using Aurena.UI;
using Aurena.UI.Editors;
using ReactiveUI;

namespace Aurena.OsIntegration;

/// <summary>
///     The "OS Integration" section of the Settings editor: how much of itself Aurena hands to the computer
///     it is running on.
///     <para>
///         Three switches rather than one, because they are three separate wants and three separate
///         tear-downs; see <see cref="OsIntegrationSettings" />. Auto-saves like every other section — each
///         toggle persists on change, with no Apply button.
///     </para>
///     <para>
///         The switches are the user's <i>intent</i> and are remembered whatever platform they are set on;
///         whether that intent can be honoured here is a separate question, and one the section answers in
///         words (<see cref="SupportedNote" />) rather than by greying the switches out with no explanation.
///     </para>
/// </summary>
internal sealed class OsIntegrationSettingsViewModel : ViewModelBase, ISettingsSection
{
    private readonly bool _loaded;
    private readonly IMemoryMessageBus _messageBus;

    public OsIntegrationSettingsViewModel(
        IMemoryMessageBus messageBus,
        OsIntegrationSettings settings,
        INowPlayingBridge bridge,
        ISleepInhibitor inhibitor)
    {
        _messageBus = messageBus;

        ShowNowPlaying = settings.ShowNowPlaying;
        RespondToMediaKeys = settings.RespondToMediaKeys;
        PreventSleep = settings.PreventSleep;

        IsSupportedHere = bridge.Capabilities != NowPlayingCapabilities.None || inhibitor.IsSupported;

        _loaded = true;
    }

    public bool ShowNowPlaying
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            // The media-keys switch lives or dies with this one: every platform routes those keys to
            // whoever owns the now-playing surface, so there is no claim to make without it.
            this.RaisePropertyChanged(nameof(CanRespondToMediaKeys));
            Persist();
        }
    }

    public bool RespondToMediaKeys
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            Persist();
        }
    }

    public bool PreventSleep
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            Persist();
        }
    }

    /// <summary>
    ///     Whether the media-keys switch can be touched. The stored preference is left alone while it
    ///     cannot — turning the tile back on restores the choice the user last made rather than a default.
    /// </summary>
    public bool CanRespondToMediaKeys => ShowNowPlaying;

    /// <summary>Whether this computer offers anything for these switches to act on.</summary>
    public bool IsSupportedHere { get; }

    /// <summary>The line shown in place of nothing when it does not. Empty when it does.</summary>
    public string SupportedNote
        => IsSupportedHere
            ? string.Empty
            : "This computer doesn't yet offer controls Aurena can take part in. "
              + "Your choices are remembered, but nothing changes until it does.";

    public SettingsSectionCategory Category => SettingsSectionCategory.OsIntegration;

    public void Initialise()
    {
        // Nothing to refresh on open — the bound values are the settings, and this editor is their only writer.
    }

    private void Persist()
    {
        // Nothing to save while the constructor is still seeding the stored values.
        if (!_loaded)
        {
            return;
        }

        _messageBus.Publish(new OsIntegrationSettingsChangedEvent(
            ShowNowPlaying, RespondToMediaKeys, PreventSleep));
    }
}
