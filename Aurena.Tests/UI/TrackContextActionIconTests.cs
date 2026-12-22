// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.UI;
using Aurena.UI.Icons;
using Aurena.UI.TrackList;
using NSubstitute;

namespace Aurena.Tests.UI;

// The row context actions now carry an icon so the track-row menu matches the icon'd collection menus. These
// pin that the host actions declare one and that the entry view-model surfaces whatever the action declares
// (the menu renders the icon from the view-model's IconKind).
public sealed class TrackContextActionIconTests
{
    private static readonly TrackCollection Collection = new()
    {
        CollectionId = Guid.NewGuid()
    };

    [Fact]
    public void HostRowActions_DeclareAnIcon()
    {
        var bus = Substitute.For<IMemoryMessageBus>();

        Assert.NotNull(new PlayNextTrackAction(bus).IconKind);
        Assert.NotNull(new AddToQueueTrackAction(bus).IconKind);
    }

    [Fact]
    public void ViewModel_SurfacesTheActionsIcon()
    {
        var action = new IconStub(PackIcon());
        var vm = new TrackContextActionViewModel(action, new TrackActionContext(SharedTestData.Track(), Collection, 0));

        Assert.Equal(action.IconKind, vm.IconKind);
    }

    [Fact]
    public void ViewModel_LeavesIconNull_WhenTheActionHasNone()
    {
        var vm = new TrackContextActionViewModel(
            new IconStub(null), new TrackActionContext(SharedTestData.Track(), Collection, 0));

        Assert.Null(vm.IconKind);
    }

    // An arbitrary concrete descriptor for the mirror test — the specific glyph is immaterial, only that it
    // round-trips through the view-model unchanged.
    private static IconDescriptor PackIcon()
        => IconDescriptor.FromPhosphorName("FolderOpen")!.Value;

    private sealed class IconStub(IconDescriptor? icon) : ITrackContextAction
    {
        public string Label => "Stub";

        public IconDescriptor? IconKind => icon;

        public int Order => 0;

        public bool CanExecute(TrackActionContext context) => true;

        public void Execute(TrackActionContext context)
        {
        }
    }
}