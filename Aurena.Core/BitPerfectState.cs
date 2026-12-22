// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core;

/// <summary>
///     How much of bit-perfect output is actually being achieved — reported by the stages that did it,
///     never inferred from the setting.
///     <para>
///         The setting is a request. Whether it is met depends on things Aurena asks for and can be
///         refused: a device that will not move to the file's rate, and a device already held by something
///         else. A readout that showed the request would be claiming the outcome, which is the one thing
///         this mode must not do.
///     </para>
/// </summary>
public enum BitPerfectState
{
    /// <summary>Not asked for. The chain converts, equalises and fades as it is configured to.</summary>
    Off,

    /// <summary>
    ///     Asked for, but the hardware is not on the playing file's rate — it refused the change, or the
    ///     platform cannot make it. Nothing in Aurena altered the samples and the system is resampling them
    ///     anyway, which is the one outcome worth distinguishing from success.
    /// </summary>
    SystemConverting,

    /// <summary>
    ///     The chain alters nothing and the device is on the file's own rate, but it is shared with the
    ///     rest of the machine. Aurena did not change these samples; the system volume, another
    ///     application, or a device configured narrower than the file still can.
    /// </summary>
    Unaltered,

    /// <summary>
    ///     Asked for and reached: the chain alters nothing, the device is on the file's rate, and Aurena
    ///     holds it. This is the only state the word "bit-perfect" is used for.
    /// </summary>
    BitPerfect
}
