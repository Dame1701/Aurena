// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Audio.Playback;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Models;
using Aurena.UI.Common;
using IconPacks.Avalonia.PhosphorIcons;
using NSubstitute;

namespace Aurena.Tests.UI;

// The transport's two play-mode controls: an independent Shuffle toggle (the order axis) and a tri-state
// Repeat button that cycles the loop axis Off → All → One. These assert the VM drives the play service's
// Shuffle/Loop axes and surfaces the glyph, active state and tooltip the buttons bind to.
public sealed class PlayerTransportPlayModeTests
{
    private readonly IAudioPlayService _audio = Substitute.For<IAudioPlayService>();
    private readonly SyncBus _bus = new();

    private PlayerTransportViewModel CreateViewModel()
    {
        _audio.State.Returns(PlayerState.NoMedia);
        return new PlayerTransportViewModel(
            _bus, _audio, new ImmediateDispatcher(),
            new CrossfadeSettings(),
            new ThemeSettings(),
            new VuMeterViewModel(_bus, new ImmediateDispatcher(), new VuMeterSettings()),
            new PlaybackWarningViewModel(_bus, new ImmediateDispatcher()),
            new PlayQueueViewModel(_bus, new PlayQueueService(_bus), new ImmediateDispatcher()),
            new SignalChainViewModel(_bus, new ImmediateDispatcher(), new AudioOutputSettings(),
                new FakeOutputDeviceRate(), new AudioProcessingAvailability(_bus, new ImmediateDispatcher(), new AudioOutputSettings())),
            new AudioProcessingAvailability(_bus, new ImmediateDispatcher(), new AudioOutputSettings()));
    }

    [Fact]
    public void IsShuffle_SetsTheOrderAxis_IndependentlyOfLoop()
    {
        var vm = CreateViewModel();
        _audio.Loop.Returns(LoopMode.One); // loop state must be untouched by shuffling

        vm.IsShuffle = true;

        Assert.True(_audio.Shuffle);
        Assert.Equal(LoopMode.One, _audio.Loop);
    }

    [Fact]
    public void CycleLoop_AdvancesOffToAllToOneAndBackToOff()
    {
        // Start from the default (Off). No .Returns stub: the substitute must remember each Set so the
        // command's read-current-then-set cycle actually advances (a fixed stub would pin the getter).
        var vm = CreateViewModel();

        vm.CycleLoopCommand.Execute(null);
        Assert.Equal(LoopMode.All, _audio.Loop);

        vm.CycleLoopCommand.Execute(null);
        Assert.Equal(LoopMode.One, _audio.Loop);

        vm.CycleLoopCommand.Execute(null);
        Assert.Equal(LoopMode.Off, _audio.Loop);
    }

    [Theory]
    [InlineData(LoopMode.Off, false)]
    [InlineData(LoopMode.All, true)]
    [InlineData(LoopMode.One, true)]
    public void IsLooping_IsTrue_ForAnyLoopButOff(LoopMode loop, bool expected)
    {
        _audio.Loop.Returns(loop);
        var vm = CreateViewModel();

        Assert.Equal(expected, vm.IsLooping);
    }

    [Theory]
    [InlineData(LoopMode.Off, PackIconPhosphorIconsKind.Repeat)]
    [InlineData(LoopMode.All, PackIconPhosphorIconsKind.Repeat)]
    [InlineData(LoopMode.One, PackIconPhosphorIconsKind.RepeatOnce)]
    public void LoopIcon_ShowsRepeatOnce_OnlyForRepeatOne(LoopMode loop, PackIconPhosphorIconsKind expected)
    {
        _audio.Loop.Returns(loop);
        var vm = CreateViewModel();

        Assert.Equal(expected, vm.LoopIcon);
    }

    [Fact]
    public void LoopTooltip_NamesEachState()
    {
        var vm = CreateViewModel();

        _audio.Loop.Returns(LoopMode.Off);
        Assert.Equal("Repeat off", vm.LoopTooltipTitle);

        _audio.Loop.Returns(LoopMode.All);
        Assert.Equal("Repeat all", vm.LoopTooltipTitle);

        _audio.Loop.Returns(LoopMode.One);
        Assert.Equal("Repeat one", vm.LoopTooltipTitle);
    }
}