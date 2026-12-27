// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -

namespace Aurena.Testing;

/// <summary>
///     How many descriptors a leak test lets <c>cycles</c> operations gain before calling it a leak. A real leak
///     costs at least two per operation (a pipeline's bus holds a poll pair), so the tolerance sits well below that.
/// </summary>
/// <remarks>
///     On Windows the count is the whole process's handle count, not a descriptor table, and it includes the handles
///     of .NET thread-pool threads. Async operations grow the pool and its idle threads linger for many seconds after
///     the operations finish, long past any settle a test can afford, holding a few handles each. That noise reached
///     six on windows-latest with nothing leaked, so Windows allows one per operation: still half of a real leak.
/// </remarks>
public static class DescriptorLeakTolerance
{
    public static int For(int cycles) => OperatingSystem.IsWindows() ? cycles : cycles / 4;
}
