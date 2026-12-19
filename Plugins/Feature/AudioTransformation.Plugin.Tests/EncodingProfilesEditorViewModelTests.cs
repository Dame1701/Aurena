// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Encoding.Formats.Flac;
using Aurena.Testing;
using NSubstitute;

namespace AudioTransformation.Plugin.Tests;

public sealed class EncodingProfilesEditorViewModelTests
{
    [Fact]
    public void SelectingAProfileWhoseFormatHasNoDescriptor_Throws_RatherThanShowingAnotherFormat()
    {
        var vm = new EncodingProfilesEditorViewModel(
            Substitute.For<IEncodingProfileService>(), new SyncBus(), [new FlacFormatDescriptor()]);
        var mp3Profile = new EncodingProfileItem { Id = Guid.NewGuid(), Name = "Portable", Format = EncodingFormat.Mp3 };

        Assert.Throws<InvalidOperationException>(() => vm.SelectedProfile = mp3Profile);
    }
}
