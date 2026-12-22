// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Infrastructure.Data.Services;

namespace Aurena.Tests.Infrastructure;

// The Linux trash service's argument building is the hardware-independent part; the actual gio execution needs
// a real desktop session with gio present, exercised opt-in.
public sealed class LinuxTrashServiceTests
{
    [Fact]
    public void GioTrash_EndsOptionParsing_SoAPathStartingWithDashIsTreatedAsAFile()
    {
        var (file, args) = LinuxTrashService.BuildGioTrash("-weird-name");

        Assert.Equal("gio", file);
        Assert.Equal(["trash", "--", "-weird-name"], args);
    }
}